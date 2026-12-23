using AudioMix.Core;

namespace AudioMix.Application;

public readonly record struct MixApplicationId
{
    public string? StableId { get; }
    public bool IsSystemSounds { get; }
    public SessionKey? UnidentifiedSession { get; }
    internal string? PersistentKey => IsSystemSounds ? "SYSTEM-SOUNDS" : StableId;

    internal static bool IsPersistentKey(string key) => key == "SYSTEM-SOUNDS" ||
        key.StartsWith("PATH:", StringComparison.Ordinal) || key.StartsWith("APP:", StringComparison.Ordinal) ||
        key.StartsWith("PACKAGE:", StringComparison.Ordinal) || key.StartsWith("EXE:", StringComparison.Ordinal);

    private MixApplicationId(string? stableId, bool isSystemSounds, SessionKey? unidentifiedSession) =>
        (StableId, IsSystemSounds, UnidentifiedSession) = (stableId, isSystemSounds, unidentifiedSession);

    public static MixApplicationId FromSession(PlaybackSession session)
    {
        if (session.IsSystemSounds)
            return new(null, true, null);
        var executable = ExecutableNames.Normalize(session.ExecutableName);
        var stableId = session.Identity?.StableId ?? (executable is null ? null : "EXE:" + executable);
        return stableId is null
            ? new(null, false, session.Key)
            : new(stableId, false, null);
    }
}

public sealed record MixedSession(PlaybackSession Session, MixApplicationId ApplicationId,
    ApplicationCategory Category, MixControls Application, MixControls CategoryControls, MixControls Effective)
{
    public string? DisplayName { get; init; }
}

public sealed record MixSnapshot(MixLevel Balance, IReadOnlyList<MixedSession> Sessions)
{
    public IReadOnlyList<PlaybackDevice> Devices { get; init; } = [];
    public IReadOnlyDictionary<ApplicationCategory, MixControls> Categories { get; init; } =
        new Dictionary<ApplicationCategory, MixControls>();
    public IReadOnlyList<string> Errors { get; init; } = [];
    public string? MonitoredEndpointId { get; init; }
    public int OtherEndpointSessionCount { get; init; }
    public StoredMixer Mixer { get; init; } = new();
}

// Null selection retains the all-endpoint behavior of diagnostics. A selection with
// no explicit ID follows the Windows multimedia playback default.
public sealed record PlaybackSelection(string? EndpointId)
{
    public static PlaybackSelection FollowDefault { get; } = new((string?)null);
}

public sealed class AudioMixer(IAudioEngine engine, SessionClassification classification,
    PlaybackSelection? initialSelection = null, StoredMixer? saved = null) : IDisposable
{
    private const float VolumeTolerance = 0.000001f;
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly Dictionary<MixApplicationId, ApplicationState> applications = [];
    private readonly Dictionary<ApplicationCategory, MixControls> categories =
        saved?.Categories.ToDictionary(pair => pair.Key, pair => pair.Value.ToControls()) ?? [];
    private readonly Dictionary<string, StoredLevel> storedApplications = saved?.Applications.ToDictionary() ?? [];
    private MixLevel balance = new(saved?.Balance ?? 0.5f);
    private ApplicationClassifier? lastValidClassifier;
    private PlaybackSelection? selection = initialSelection;
    private readonly HashSet<SessionKey> controlledSessions = [];
    private readonly Dictionary<SessionKey, RestoreState> restoreStates = [];

    public Task<MixSnapshot> RefreshAsync(CancellationToken cancellationToken = default) =>
        UpdateAsync(null, cancellationToken);

    public Task<MixSnapshot> SelectPlaybackEndpointAsync(PlaybackSelection value,
        CancellationToken cancellationToken = default) => UpdateAsync(null, cancellationToken, value);

    public Task<MixSnapshot> SetApplicationAsync(MixApplicationId id, MixLevel? volume = null,
        bool? muted = null, CancellationToken cancellationToken = default) =>
        UpdateAsync(() =>
        {
            if (!applications.TryGetValue(id, out var state))
                throw new KeyNotFoundException("The selected application is unavailable.");
            state.Controls = Change(state.Controls, volume, muted);
        }, cancellationToken);

    public Task<MixSnapshot> SetCategoryAsync(ApplicationCategory category, MixLevel? volume = null,
        bool? muted = null, CancellationToken cancellationToken = default)
    {
        if (!Enum.IsDefined(category))
            throw new ArgumentOutOfRangeException(nameof(category));
        return UpdateAsync(() => categories[category] = Change(GetCategory(category), volume, muted),
            cancellationToken);
    }

    public Task<MixSnapshot> SetBalanceAsync(MixLevel value, CancellationToken cancellationToken = default) =>
        UpdateAsync(() => balance = value, cancellationToken);

    public Task<MixSnapshot> ResetMixerAsync(CancellationToken cancellationToken = default) =>
        UpdateAsync(() =>
        {
            balance = MixLevel.Center;
            categories.Clear();
            storedApplications.Clear();
            foreach (var application in applications.Values)
                application.Controls = MixControls.Default;
        }, cancellationToken);

    public async Task<StoredMixer> FinishAsync(MixerExitBehavior behavior, CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var snapshot = await engine.GetSnapshotAsync().ConfigureAwait(false);
            foreach (var group in snapshot.Sessions.Where(session => restoreStates.ContainsKey(session.Key))
                .GroupBy(MixApplicationId.FromSession))
                ObserveApplication(group.Key, group);

            // Readback can expose an edit before its notification. Edits already
            // visible in a notification retain the revision order applied above.
            foreach (var session in snapshot.Sessions)
            {
                if (!restoreStates.TryGetValue(session.Key, out var state))
                    continue;

                var application = applications[MixApplicationId.FromSession(session)];
                if (state.WrittenVolume is { } volume && Math.Abs(volume - session.Volume) > VolumeTolerance &&
                    !state.HasCurrentVolumeEdit(session))
                    application.Controls = application.Controls with { Volume = new MixLevel(session.Volume) };
                if (state.WrittenMute is { } muted && muted != session.IsMuted && !state.HasCurrentMuteEdit(session))
                    application.Controls = application.Controls with { IsMuted = session.IsMuted };
            }

            if (behavior == MixerExitBehavior.LeaveOutput)
                return CaptureMixer();

            foreach (var session in snapshot.Sessions)
            {
                if (!restoreStates.TryGetValue(session.Key, out var state))
                    continue;

                state.Observe(session);
                var application = applications[MixApplicationId.FromSession(session)].Controls;
                var volume = behavior == MixerExitBehavior.RestoreOriginal
                    ? state.OriginalVolume : application.Volume.Value;
                var muted = behavior == MixerExitBehavior.RestoreOriginal
                    ? state.OriginalMuted : application.IsMuted;
                try
                {
                    if (state.WrittenMute == session.IsMuted && muted && !session.IsMuted)
                        await RestoreMuteAsync(session, true).ConfigureAwait(false);
                    if (state.WrittenVolume is { } lastVolume &&
                        Math.Abs(lastVolume - session.Volume) <= VolumeTolerance &&
                        Math.Abs(volume - session.Volume) > VolumeTolerance)
                        await RestoreVolumeAsync(session, lastVolume, volume).ConfigureAwait(false);
                    if (state.WrittenMute == session.IsMuted && !muted && session.IsMuted)
                        await RestoreMuteAsync(session, false).ConfigureAwait(false);
                }
                catch (AudioSessionUnavailableException) { }
            }
            return CaptureMixer();
        }
        finally { gate.Release(); }
    }

    private Task RestoreMuteAsync(PlaybackSession session, bool mute) =>
        engine is IConditionalSessionControl conditional
            ? conditional.SetMuteIfCurrentAsync(session.Key, session.IsMuted, mute)
            : engine.SetMuteAsync(session.Key, mute);

    private Task RestoreVolumeAsync(PlaybackSession session, float expected, float volume) =>
        engine is IConditionalSessionControl conditional
            ? conditional.SetVolumeIfCurrentAsync(session.Key, new SessionVolume(expected), new SessionVolume(volume))
            : engine.SetVolumeAsync(session.Key, new SessionVolume(volume));

    public Task<MixSnapshot> RestoreApplicationLevelsAsync(CancellationToken cancellationToken = default) =>
        UpdateAsync(() =>
        {
            categories.Clear();
            balance = MixLevel.Center;
        }, cancellationToken);

    // Hosts give this loop exclusive ownership of the audio engine's change reader.
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        await RefreshAsync(cancellationToken).ConfigureAwait(false);
        while (await engine.Changes.WaitToReadAsync(cancellationToken).ConfigureAwait(false))
        {
            engine.Changes.TryRead(out _);
            await RefreshAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    public void Dispose() => gate.Dispose();

    private async Task<MixSnapshot> UpdateAsync(Action? update, CancellationToken cancellationToken,
        PlaybackSelection? newSelection = null)
    {
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var snapshot = await engine.GetSnapshotAsync().ConfigureAwait(false);
            selection = newSelection ?? selection;
            var monitored = selection is null ? null : snapshot.Devices.FirstOrDefault(device =>
                device.IsAvailable && (selection.EndpointId is { } id ? device.Id == id : device.IsDefault));
            bool IsMonitored(PlaybackSession session) => selection is null || session.Key.DeviceId == monitored?.Id;
            var relevant = snapshot.Sessions.Where(session =>
                IsMonitored(session) || controlledSessions.Contains(session.Key)).ToArray();
            ApplicationClassifier classifier;
            string? classificationError = null;
            try
            {
                classifier = await classification.LoadClassifierAsync(cancellationToken).ConfigureAwait(false);
                lastValidClassifier = classifier;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
            {
                classifier = lastValidClassifier ??
                    await classification.LoadBuiltInClassifierAsync(cancellationToken).ConfigureAwait(false);
                classificationError = $"Classification preferences could not be read. " +
                    $"Using {(lastValidClassifier is null ? "built-in rules" : "the last valid rules")}. {ex.Message}";
            }
            var classified = SessionClassification.Classify(relevant, classifier);
            var groups = classified.GroupBy(item => MixApplicationId.FromSession(item.Session)).ToArray();
            var activeApplications = groups.Select(group => group.Key).ToHashSet();
            foreach (var id in applications.Keys.Where(id =>
                id.UnidentifiedSession.HasValue && !activeApplications.Contains(id)).ToArray())
                applications.Remove(id);

            foreach (var group in groups)
                ObserveApplication(group.Key, group.Select(item => item.Session));

            update?.Invoke();
            var mixed = new List<MixedSession>(classified.Count);
            var liveKeys = relevant.Select(session => session.Key).ToHashSet();
            controlledSessions.RemoveWhere(key => !liveKeys.Contains(key));
            foreach (var key in restoreStates.Keys.Where(key => !liveKeys.Contains(key)).ToArray())
                restoreStates.Remove(key);
            foreach (var item in classified)
            {
                var session = item.Session;
                var id = MixApplicationId.FromSession(session);
                var app = applications[id].Controls;
                var inScope = IsMonitored(session);
                var category = GetCategory(item.Category);
                var effective = inScope ? MixingPolicy.Calculate(app, category, item.Category, balance) : app;
                try
                {
                    if (inScope)
                        controlledSessions.Add(session.Key);
                    if (!restoreStates.TryGetValue(session.Key, out var restore))
                    {
                        restore = new RestoreState(session);
                        restoreStates.Add(session.Key, restore);
                    }
                    restore.Observe(session);
                    if (effective.IsMuted && !session.IsMuted)
                    {
                        await engine.SetMuteAsync(session.Key, true).ConfigureAwait(false);
                        restore.WrittenMute = true;
                    }
                    var targetVolume = effective.Volume.Value;
                    if (Math.Abs(session.Volume - targetVolume) > VolumeTolerance)
                    {
                        await engine.SetVolumeAsync(session.Key, new SessionVolume(targetVolume))
                            .ConfigureAwait(false);
                        restore.WrittenVolume = targetVolume;
                    }
                    if (!effective.IsMuted && session.IsMuted)
                    {
                        await engine.SetMuteAsync(session.Key, false).ConfigureAwait(false);
                        restore.WrittenMute = false;
                    }

                    if (inScope)
                        mixed.Add(new MixedSession(session, id, item.Category, app, category, effective)
                            { DisplayName = item.Decision.DisplayName });
                    else
                    {
                        controlledSessions.Remove(session.Key);
                        restoreStates.Remove(session.Key);
                    }
                }
                catch (AudioSessionUnavailableException)
                {
                    controlledSessions.Remove(session.Key);
                    restoreStates.Remove(session.Key);
                    // The Windows session can disappear between enumeration and a write.
                }
            }

            return new MixSnapshot(balance, mixed)
            {
                Devices = snapshot.Devices,
                MonitoredEndpointId = monitored?.Id,
                OtherEndpointSessionCount = snapshot.Sessions.Count(session => !IsMonitored(session)),
                Categories = new Dictionary<ApplicationCategory, MixControls>(categories),
                Mixer = CaptureMixer(),
                Errors = classificationError is null ? snapshot.Errors : [.. snapshot.Errors, classificationError]
            };
        }
        finally
        {
            gate.Release();
        }
    }

    private StoredMixer CaptureMixer()
    {
        foreach (var (id, state) in applications)
        {
            if (id.PersistentKey is { } key && MixApplicationId.IsPersistentKey(key))
                storedApplications[key] = StoredLevel.FromControls(state.Controls);
        }
        return new StoredMixer
        {
            Balance = balance.Value,
            Applications = storedApplications.ToDictionary(),
            Categories = categories.ToDictionary(pair => pair.Key, pair => StoredLevel.FromControls(pair.Value))
        };
    }

    private void ObserveApplication(MixApplicationId id, IEnumerable<PlaybackSession> sessions)
    {
        if (!applications.TryGetValue(id, out var state))
        {
            var first = sessions.First();
            state = new ApplicationState
            {
                Controls = FindStoredLevel(id.PersistentKey, first.Identity?.ExecutablePath) is { } remembered
                    ? remembered.ToControls()
                    : new MixControls(new MixLevel(first.Volume), sessions.Any(session => session.IsMuted))
            };
            applications.Add(id, state);
        }

        foreach (var session in sessions)
        {
            if (session.ExternalVolume is { } volume && volume.Revision > state.VolumeRevision)
            {
                state.Controls = state.Controls with { Volume = new MixLevel(volume.Value) };
                state.VolumeRevision = volume.Revision;
            }
            if (session.ExternalMute is { } mute && mute.Revision > state.MuteRevision)
            {
                state.Controls = state.Controls with { IsMuted = mute.Value };
                state.MuteRevision = mute.Revision;
            }
        }
    }

    private StoredLevel? FindStoredLevel(string? key, string? executablePath)
    {
        if (key is null)
            return null;
        if (storedApplications.TryGetValue(key, out var saved))
            return saved;
        if (executablePath is null || key != "PATH:" + ApplicationIdentityResolver.StableDesktopPath(executablePath).ToUpperInvariant())
            return null;

        var oldKey = "PATH:" + executablePath.ToUpperInvariant();
        if (oldKey == key)
            return null;
        if (storedApplications.TryGetValue(oldKey, out saved))
            return saved;

        // Carry forward the most recent known version from this installation root.
        return storedApplications.Where(entry => entry.Key.StartsWith("PATH:", StringComparison.Ordinal) &&
                entry.Key != key && "PATH:" + ApplicationIdentityResolver.StableDesktopPath(entry.Key[5..]) == key)
            .Select(entry =>
            {
                var filename = ExecutableNames.FileName(entry.Key);
                var directory = ExecutableNames.FileName(entry.Key[..^(filename.Length + 1)]);
                return (Version: Version.Parse(directory[4..]), entry.Value);
            })
            .OrderByDescending(entry => entry.Version)
            .Select(entry => entry.Value)
            .FirstOrDefault();
    }

    private MixControls GetCategory(ApplicationCategory category) =>
        categories.GetValueOrDefault(category, MixControls.Default);

    private static MixControls Change(MixControls current, MixLevel? volume, bool? muted) =>
        new(volume ?? current.Volume, muted ?? current.IsMuted);

    private sealed class ApplicationState
    {
        public MixControls Controls { get; set; }
        public long VolumeRevision { get; set; }
        public long MuteRevision { get; set; }
    }

    private sealed class RestoreState(PlaybackSession initial)
    {
        private long volumeRevision = initial.ExternalVolume?.Revision ?? 0;
        private long muteRevision = initial.ExternalMute?.Revision ?? 0;
        public float OriginalVolume { get; private set; } = initial.Volume;
        public bool OriginalMuted { get; private set; } = initial.IsMuted;
        public float? WrittenVolume { get; set; }
        public bool? WrittenMute { get; set; }

        public bool HasCurrentVolumeEdit(PlaybackSession session) =>
            session.ExternalVolume is { } volume && volume.Revision > volumeRevision &&
            Math.Abs(volume.Value - session.Volume) <= VolumeTolerance;

        public bool HasCurrentMuteEdit(PlaybackSession session) =>
            session.ExternalMute is { } mute && mute.Revision > muteRevision && mute.Value == session.IsMuted;

        public void Observe(PlaybackSession session)
        {
            if (session.ExternalVolume is { } volume && volume.Revision > volumeRevision)
            {
                if (WrittenVolume is { } written && Math.Abs(written - session.Volume) > VolumeTolerance &&
                    HasCurrentVolumeEdit(session))
                    WrittenVolume = null;
                OriginalVolume = volume.Value;
                volumeRevision = volume.Revision;
            }
            if (session.ExternalMute is { } mute && mute.Revision > muteRevision)
            {
                if (WrittenMute is { } written && written != session.IsMuted && HasCurrentMuteEdit(session))
                    WrittenMute = null;
                OriginalMuted = mute.Value;
                muteRevision = mute.Revision;
            }
        }
    }
}
