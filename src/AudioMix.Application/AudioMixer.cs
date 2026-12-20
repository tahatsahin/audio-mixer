using AudioMix.Core;

namespace AudioMix.Application;

public readonly record struct MixApplicationId
{
    public string? StableId { get; }
    public bool IsSystemSounds { get; }
    public SessionKey? UnidentifiedSession { get; }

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
    ApplicationCategory Category, MixControls Application, MixControls CategoryControls, MixControls Effective);

public sealed record MixSnapshot(MixLevel Balance, IReadOnlyList<MixedSession> Sessions)
{
    public IReadOnlyList<PlaybackDevice> Devices { get; init; } = [];
    public IReadOnlyDictionary<ApplicationCategory, MixControls> Categories { get; init; } =
        new Dictionary<ApplicationCategory, MixControls>();
    public IReadOnlyList<string> Errors { get; init; } = [];
}

public sealed class AudioMixer(IAudioEngine engine, SessionClassification classification) : IDisposable
{
    private const float VolumeTolerance = 0.000001f;
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly Dictionary<MixApplicationId, ApplicationState> applications = [];
    private readonly Dictionary<ApplicationCategory, MixControls> categories = [];
    private MixLevel balance = MixLevel.Center;
    private ApplicationClassifier? lastValidClassifier;

    public Task<MixSnapshot> RefreshAsync(CancellationToken cancellationToken = default) =>
        UpdateAsync(null, cancellationToken);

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

    private async Task<MixSnapshot> UpdateAsync(Action? update, CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var snapshot = await engine.GetSnapshotAsync().ConfigureAwait(false);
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
            var classified = SessionClassification.Classify(snapshot.Sessions, classifier);
            var groups = classified.GroupBy(item => MixApplicationId.FromSession(item.Session)).ToArray();
            var activeApplications = groups.Select(group => group.Key).ToHashSet();
            foreach (var id in applications.Keys.Where(id =>
                id.UnidentifiedSession.HasValue && !activeApplications.Contains(id)).ToArray())
                applications.Remove(id);

            foreach (var group in groups)
                ObserveApplication(group);

            update?.Invoke();
            var mixed = new List<MixedSession>(classified.Count);
            foreach (var item in classified)
            {
                var session = item.Session;
                var id = MixApplicationId.FromSession(session);
                var app = applications[id].Controls;
                var category = GetCategory(item.Category);
                var effective = MixingPolicy.Calculate(app, category, item.Category, balance);
                try
                {
                    if (effective.IsMuted && !session.IsMuted)
                        await engine.SetMuteAsync(session.Key, true).ConfigureAwait(false);
                    var targetVolume = effective.Volume.Value;
                    if (Math.Abs(session.Volume - targetVolume) > VolumeTolerance)
                        await engine.SetVolumeAsync(session.Key, new SessionVolume(targetVolume))
                            .ConfigureAwait(false);
                    if (!effective.IsMuted && session.IsMuted)
                        await engine.SetMuteAsync(session.Key, false).ConfigureAwait(false);

                    mixed.Add(new MixedSession(session, id, item.Category, app, category, effective));
                }
                catch (AudioSessionUnavailableException)
                {
                    // The Windows session can disappear between enumeration and a write.
                }
            }

            return new MixSnapshot(balance, mixed)
            {
                Devices = snapshot.Devices,
                Categories = new Dictionary<ApplicationCategory, MixControls>(categories),
                Errors = classificationError is null ? snapshot.Errors : [.. snapshot.Errors, classificationError]
            };
        }
        finally
        {
            gate.Release();
        }
    }

    private void ObserveApplication(IGrouping<MixApplicationId, ClassifiedSession> group)
    {
        if (!applications.TryGetValue(group.Key, out var state))
        {
            var first = group.First().Session;
            state = new ApplicationState
            {
                Controls = new MixControls(new MixLevel(first.Volume), group.Any(item => item.Session.IsMuted)),
                VolumeRevision = group.Max(item => item.Session.ExternalVolume?.Revision ?? 0),
                MuteRevision = group.Max(item => item.Session.ExternalMute?.Revision ?? 0)
            };
            applications.Add(group.Key, state);
            return;
        }

        foreach (var item in group)
        {
            var session = item.Session;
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
}
