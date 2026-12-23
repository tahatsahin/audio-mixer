using System.Collections.ObjectModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Channels;
using System.Windows.Media;
using System.Windows.Threading;
using AudioMix.Application;
using AudioMix.Core;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AudioMix.Desktop;

internal sealed partial class MixerViewModel(
    IAudioEngine engine, AudioMixer mixer, IClassificationPreferences preferences, ApplicationIcons icons,
    IAudioMeterSource meterSource, int meterHz, IPlaybackEndpointControl endpointControl,
    SettingsSession? configuration = null)
    : ObservableObject
{
    private readonly CancellationTokenSource lifetime = new();
    private readonly Channel<bool> updates = Channel.CreateBounded<bool>(new BoundedChannelOptions(1)
    {
        FullMode = BoundedChannelFullMode.DropWrite
    });
    private readonly Dictionary<(object Owner, string Property), Func<CancellationToken, Task<MixSnapshot>>>
        pending = [];
    private readonly Dictionary<MixApplicationId, ApplicationStrip> applications = [];
    private readonly MeterSampler meterSampler = new(meterSource);
    private readonly DispatcherTimer meterTimer = new(DispatcherPriority.Background)
    {
        Interval = TimeSpan.FromSeconds(1d / meterHz)
    };
    private IReadOnlyList<MixedSession> meterTopology = [];
    private Task? meterRead;
    private bool meterWindowVisible;
    private Task? worker;
    private Task? monitor;
    private bool applying;
    private bool refreshRequested = true;
    private bool hasSnapshot;
    private string requestedEndpoint = configuration?.Value is { FollowDefault: false } settings
        ? settings.PreferredEndpointId ?? "" : "";
    private string? requestedEndpointName;
    private string? monitoredEndpoint;
    private bool processing;
    private MixSnapshot? lastSnapshot;

    public sealed record EndpointOption(string Id, string Label)
    {
        public override string ToString() => Label;
    }

    public IReadOnlyList<CategoryStrip> Categories { get; private set; } = [];
    public IReadOnlyList<int> MeterRates { get; } = new[] { 5, 10, 20, 25, 30, meterHz }.Distinct().Order().ToArray();

    [ObservableProperty]
    private int meterRefreshRate = meterHz;

    [ObservableProperty]
    private int applicationCount;

    [ObservableProperty]
    private int sessionCount;

    [ObservableProperty]
    private int activeSessionCount;

    [ObservableProperty]
    private string engineStatus = "Connecting";

    partial void OnMeterRefreshRateChanged(int value)
    {
        if (value is >= 5 and <= 30)
        {
            meterTimer.Interval = TimeSpan.FromSeconds(1d / value);
            configuration?.Change(settings => settings with { MeterRate = value });
        }
    }

    [ObservableProperty]
    private string outputDevice = "Detecting playback devices…";

    [ObservableProperty]
    private string? unavailableEndpointNotice;

    [ObservableProperty]
    private string windowsPlaybackDefault = "Unavailable";

    [ObservableProperty]
    private string windowsCommunicationsDefault = "Unavailable";

    [ObservableProperty]
    private IReadOnlyList<EndpointOption> endpointOptions = [new("", "Follow Windows playback default")];

    [ObservableProperty]
    private string? selectedEndpointKey = "";

    [ObservableProperty]
    private double masterVolume;

    [ObservableProperty]
    private bool masterMuted;

    [ObservableProperty]
    private bool canSetMasterVolume;

    [ObservableProperty]
    private bool canSetMasterMute;

    [ObservableProperty]
    private string? otherEndpointNotice;

    [ObservableProperty]
    private string? error;

    [ObservableProperty]
    private bool ready;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ChatBalancePercent))]
    [NotifyPropertyChangedFor(nameof(GameBalancePercent))]
    [NotifyPropertyChangedFor(nameof(ChatGainPercent))]
    [NotifyPropertyChangedFor(nameof(GameGainPercent))]
    private double balance = 50;

    public int GameBalancePercent => (int)Math.Round(Balance);
    public int ChatBalancePercent => 100 - GameBalancePercent;
    public int ChatGainPercent => GainPercent(ApplicationCategory.Chat);
    public int GameGainPercent => GainPercent(ApplicationCategory.Game);

    private int GainPercent(ApplicationCategory category) =>
        (int)Math.Round(100 * MixingPolicy.GetChatMixMultiplier(category, ToLevel(Balance)));

    [RelayCommand]
    private void ResetBalance() => Balance = 50;

    public bool PerformAudioShortcut(HotkeyAction action, int balanceStep)
    {
        if (!Ready || lifetime.IsCancellationRequested)
            return false;

        switch (action)
        {
            case HotkeyAction.IncreaseGame:
            case HotkeyAction.IncreaseChat:
                var previous = GameBalancePercent;
                Balance = HotkeyPreferences.NudgeBalance(previous, balanceStep, action == HotkeyAction.IncreaseGame);
                return previous != GameBalancePercent;
            case HotkeyAction.ResetChatMix:
                var changed = Balance != 50;
                ResetBalance();
                return changed;
            case HotkeyAction.ToggleGameMute:
            case HotkeyAction.ToggleChatMute:
                var category = action == HotkeyAction.ToggleGameMute ? ApplicationCategory.Game : ApplicationCategory.Chat;
                var strip = Categories.First(item => item.Category == category);
                strip.Muted = !strip.Muted;
                return true;
            case HotkeyAction.IncreaseMaster:
            case HotkeyAction.DecreaseMaster:
                if (!CanSetMasterVolume)
                    return false;
                MasterVolume = Math.Clamp(Math.Round(MasterVolume) +
                    (action == HotkeyAction.IncreaseMaster ? 5 : -5), 0, 100);
                return true;
            default:
                return false;
        }
    }

    partial void OnSelectedEndpointKeyChanged(string? value)
    {
        if (applying || value is null || lifetime.IsCancellationRequested)
            return;

        requestedEndpoint = value;
        configuration?.Change(settings => settings with
        {
            FollowDefault = value.Length == 0,
            PreferredEndpointId = value.Length == 0 ? settings.PreferredEndpointId : value
        });
        requestedEndpointName = EndpointOptions.FirstOrDefault(option => option.Id == value)?.Label;
        CanSetMasterVolume = CanSetMasterMute = false;
        pending.Remove((this, nameof(MasterVolume)));
        pending.Remove((this, nameof(MasterMuted)));
        var selection = value.Length == 0 ? PlaybackSelection.FollowDefault : new PlaybackSelection(value);
        Queue(this, nameof(SelectedEndpointKey), token => mixer.SelectPlaybackEndpointAsync(selection, token));
    }

    partial void OnMasterVolumeChanged(double value)
    {
        if (CanSetMasterVolume && monitoredEndpoint is { } id)
            Queue(this, nameof(MasterVolume), async token =>
            {
                await endpointControl.SetEndpointVolumeAsync(id, new SessionVolume((float)(value / 100)));
                return await mixer.RefreshAsync(token);
            });
    }

    partial void OnMasterMutedChanged(bool value)
    {
        if (CanSetMasterMute && monitoredEndpoint is { } id)
            Queue(this, nameof(MasterMuted), async token =>
            {
                await endpointControl.SetEndpointMuteAsync(id, value);
                return await mixer.RefreshAsync(token);
            });
    }

    public void RecoverAfterResume() => Queue(this, nameof(RecoverAfterResume), async token =>
    {
        await endpointControl.RecoverEndpointsAsync(token);
        return await mixer.RefreshAsync(token);
    });

    public void Start()
    {
        ApplyAppearance();
        meterTimer.Tick += MeterTick;
        Categories = Enum.GetValues<ApplicationCategory>().Select(category => new CategoryStrip(this, category)).ToArray();
        OnPropertyChanged(nameof(Categories));
        worker = RunAsync(lifetime.Token);
        monitor = MonitorAsync(lifetime.Token);
        updates.Writer.TryWrite(true);
    }

    public void ApplyAppearance() => RefreshClassification();

    public void RefreshClassification()
    {
        refreshRequested = true;
        updates.Writer.TryWrite(true);
    }

    public void ResetMixer() =>
        Queue(this, nameof(ResetMixer), token => mixer.ResetMixerAsync(token));

    public IReadOnlyList<PlaybackDevice> ConnectedEndpoints =>
        lastSnapshot?.Devices.Where(device => device.IsAvailable).ToArray() ?? [];

    public void SetMeterVisibility(bool visible)
    {
        var showing = visible && !meterWindowVisible;
        meterWindowVisible = visible;
        if (showing && lastSnapshot is { } snapshot)
            Apply(snapshot);
        else
            UpdateMeterPolling();
    }

    private void UpdateMeterPolling()
    {
        var enabled = meterWindowVisible && meterTopology.Count > 0;
        meterSampler.SetVisible(enabled);
        if (enabled)
            meterTimer.Start();
        else if (meterTimer.IsEnabled)
        {
            meterTimer.Stop();
            ApplyMeters(null);
        }
    }

    private void MeterTick(object? sender, EventArgs e)
    {
        if (meterRead is null || meterRead.IsCompleted)
            meterRead = ReadMetersAsync();
    }

    private async Task ReadMetersAsync()
    {
        try
        {
            var frame = await meterSampler.SampleAsync(() => meterTopology, monitoredEndpoint);
            if (frame is not null)
                ApplyMeters(frame);
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException)
        {
            ApplyMeters(null);
        }
    }

    private void ApplyMeters(MeterFrame? frame)
    {
        foreach (var category in Categories)
            category.Meter.Update(frame?.Categories.GetValueOrDefault(category.Category) ?? default);
        foreach (var (id, application) in applications)
            application.Meter.Update(frame?.Applications.GetValueOrDefault(id) ?? default);
    }

    partial void OnBalanceChanged(double value) =>
        Queue(this, nameof(Balance), token => mixer.SetBalanceAsync(ToLevel(value), token));

    internal void Queue(object owner, string property, Func<CancellationToken, Task<MixSnapshot>> command)
    {
        if (applying || lifetime.IsCancellationRequested)
            return;
        pending[(owner, property)] = command;
        updates.Writer.TryWrite(true);
    }

    internal bool IsPending(object owner, string property) => pending.ContainsKey((owner, property));

    internal Task<MixSnapshot> ChangeCategoryLevelAsync(ApplicationCategory category, double value,
        CancellationToken token) => mixer.SetCategoryAsync(category, volume: ToLevel(value), cancellationToken: token);

    internal Task<MixSnapshot> ChangeCategoryMuteAsync(ApplicationCategory category, bool value,
        CancellationToken token) => mixer.SetCategoryAsync(category, muted: value, cancellationToken: token);

    internal Task<MixSnapshot> ChangeApplicationLevelAsync(MixApplicationId id, double value,
        CancellationToken token) => mixer.SetApplicationAsync(id, volume: ToLevel(value), cancellationToken: token);

    internal Task<MixSnapshot> ChangeApplicationMuteAsync(MixApplicationId id, bool value,
        CancellationToken token) => mixer.SetApplicationAsync(id, muted: value, cancellationToken: token);

    internal async Task<MixSnapshot> ReassignAsync(string executable, ApplicationCategory? category,
        CancellationToken token)
    {
        await preferences.SetOverrideAsync(executable, category, token);
        return await mixer.RefreshAsync(token);
    }

    public async Task StopAsync(MixerExitBehavior behavior = MixerExitBehavior.RemoveMixEffects)
    {
        SetMeterVisibility(false);
        meterTimer.Tick -= MeterTick;
        for (var attempt = 0; attempt < 50 && (processing || pending.Count > 0) && worker?.IsCompleted == false; attempt++)
            await Task.Delay(20);
        lifetime.Cancel();
        try
        {
            await Task.WhenAll(worker ?? Task.CompletedTask, monitor ?? Task.CompletedTask,
                meterRead ?? Task.CompletedTask);
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested)
        {
        }
        finally
        {
            lifetime.Dispose();
        }

        if (hasSnapshot)
        {
            var profile = await mixer.FinishAsync(behavior);
            configuration?.UpdateMixer(profile);
        }
    }

    private async Task MonitorAsync(CancellationToken token)
    {
        while (await engine.Changes.WaitToReadAsync(token))
        {
            engine.Changes.TryRead(out _);
            refreshRequested = true;
            updates.Writer.TryWrite(true);
        }
    }

    private async Task RunAsync(CancellationToken token)
    {
        while (await updates.Reader.WaitToReadAsync(token))
        {
            updates.Reader.TryRead(out _);
            processing = true;
            try
            {
                if (pending.Count > 0)
                {
                    var (key, command) = pending.First();
                    pending.Remove(key);
                    Apply(await command(token));
                }
                else if (refreshRequested)
                {
                    refreshRequested = false;
                    Apply(await mixer.RefreshAsync(token));
                }
            }
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or
                COMException or InvalidOperationException or KeyNotFoundException)
            {
                // Reload once so a failed reassignment or departed session does not leave optimistic values on screen.
                try { Apply(await mixer.RefreshAsync(token)); }
                catch (Exception refreshError) when (refreshError is IOException or JsonException or
                    UnauthorizedAccessException or COMException or InvalidOperationException)
                {
                    Ready = false;
                    EngineStatus = "Audio unavailable";
                }
                Error = ex.Message;
            }
            finally { processing = false; }

            if (pending.Count > 0 || refreshRequested)
                updates.Writer.TryWrite(true);
        }
    }

    private void Apply(MixSnapshot snapshot)
    {
        applying = true;
        try
        {
            hasSnapshot = true;
            lastSnapshot = snapshot;
            configuration?.UpdateMixer(snapshot.Mixer);
            meterTopology = snapshot.Sessions;
            var nextError = snapshot.Errors.LastOrDefault();
            if (nextError is not null && nextError != Error)
                configuration?.Log(nextError);
            Error = nextError;
            ApplyEndpoints(snapshot);
            if (!IsPending(this, nameof(Balance)))
                Balance = snapshot.Balance.Value * 100d;

            var groups = snapshot.Sessions.GroupBy(session => session.ApplicationId).ToArray();
            ApplicationCount = groups.Length;
            SessionCount = snapshot.Sessions.Count;
            ActiveSessionCount = snapshot.Sessions.Count(item => item.Session.State == SessionState.Active);
            EngineStatus = Error is not null ? "Audio needs attention" : Ready ? "Engine ready" : "Waiting for endpoint";
            foreach (var category in Categories)
                category.Update(snapshot.Categories.GetValueOrDefault(category.Category, MixControls.Default), snapshot.Balance);
            if (!meterWindowVisible)
                return;

            var active = groups.Select(group => group.Key).ToHashSet();
            foreach (var id in applications.Keys.Where(id => !active.Contains(id)).ToArray())
                applications.Remove(id);

            foreach (var group in groups)
            {
                var member = group.First();
                if (!applications.TryGetValue(group.Key, out var strip))
                {
                    strip = new ApplicationStrip(this, icons, member);
                    applications.Add(group.Key, strip);
                }
                strip.Update(member, group.ToArray());
                strip.ShowTechnicalDetails = configuration?.Value.ShowTechnicalDetails == true;
            }

            foreach (var category in Categories)
            {
                var rows = groups.Where(group => group.First().Category == category.Category &&
                    (configuration?.Value.ShowInactive != false || group.Any(item => item.Session.State == SessionState.Active)))
                    .Select(group => applications[group.Key]).OrderBy(strip => strip.Name, StringComparer.OrdinalIgnoreCase)
                    .ToArray();
                category.SetApplications(rows);
            }
            UpdateMeterPolling();
        }
        finally
        {
            applying = false;
        }
    }

    private void ApplyEndpoints(MixSnapshot snapshot)
    {
        static string DeviceLabel(PlaybackDevice device) =>
            device.IsAvailable ? device.Name : $"{device.Name} (unavailable)";

        WindowsPlaybackDefault = snapshot.Devices.FirstOrDefault(device => device.IsDefault) is { } playback
            ? DeviceLabel(playback) : "Unavailable";
        WindowsCommunicationsDefault = snapshot.Devices.FirstOrDefault(device => device.IsDefaultCommunications) is { } communications
            ? DeviceLabel(communications) : "Unavailable";

        var options = new List<EndpointOption> { new("", $"Follow Windows default · {WindowsPlaybackDefault}") };
        options.AddRange(PlaybackEndpointChoices.Available(snapshot.Devices)
            .OrderBy(device => device.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(device => device.Id, StringComparer.Ordinal)
            .Select(device => new EndpointOption(device.Id, device.Name)));
        var requestedDevice = snapshot.Devices.FirstOrDefault(device => device.Id == requestedEndpoint);
        requestedEndpointName = requestedDevice?.Name ?? requestedEndpointName;
        var requestedAvailable = options.Any(option => option.Id == requestedEndpoint);
        if (!EndpointOptions.SequenceEqual(options))
            EndpointOptions = options;
        SelectedEndpointKey = requestedAvailable ? requestedEndpoint : null;
        UnavailableEndpointNotice = requestedAvailable ? null :
            $"{requestedEndpointName ?? "Preferred endpoint"} (unavailable)";

        var selected = snapshot.Devices.FirstOrDefault(device => device.Id == snapshot.MonitoredEndpointId);
        var selectionPending = IsPending(this, nameof(SelectedEndpointKey));
        if (monitoredEndpoint != snapshot.MonitoredEndpointId)
        {
            meterSampler.SetVisible(false);
            ApplyMeters(null);
            // Discard edits still queued for the device that just went away.
            pending.Remove((this, nameof(MasterVolume)));
            pending.Remove((this, nameof(MasterMuted)));
        }
        monitoredEndpoint = snapshot.MonitoredEndpointId;
        Ready = selected is not null && !selectionPending;
        OutputDevice = UnavailableEndpointNotice ?? selected?.Name ?? "No default playback endpoint";
        CanSetMasterVolume = Ready && selected?.MasterVolume.HasValue == true;
        CanSetMasterMute = Ready && selected?.MasterMuted.HasValue == true;
        if (!IsPending(this, nameof(MasterVolume)))
            MasterVolume = (selected?.MasterVolume ?? 0f) * 100d;
        if (!IsPending(this, nameof(MasterMuted)))
            MasterMuted = selected?.MasterMuted ?? false;
        OtherEndpointNotice = snapshot.OtherEndpointSessionCount switch
        {
            0 => null,
            1 => "1 session on another endpoint is outside this mixer.",
            var count => $"{count} sessions on other endpoints are outside this mixer."
        };
    }

    private static MixLevel ToLevel(double percent) => new((float)(percent / 100));
}

internal sealed partial class CategoryStrip(MixerViewModel owner, ApplicationCategory category) : ObservableObject
{
    public ApplicationCategory Category { get; } = category;
    public string Name => Category.ToString();
    public string Glyph => Category switch
    {
        ApplicationCategory.Game => "\uE7FC",
        ApplicationCategory.Chat => "\uE8BD",
        ApplicationCategory.Media => "\uE768",
        ApplicationCategory.System => "\uE7F4",
        _ => "\uE10C"
    };

    public ObservableCollection<ApplicationStrip> Applications { get; } = [];
    public MeterViewModel Meter { get; } = new();

    [ObservableProperty]
    private double volume = 100;

    [ObservableProperty]
    private bool muted;

    [ObservableProperty]
    private string? attenuation;

    partial void OnVolumeChanged(double value) =>
        owner.Queue(this, nameof(Volume), token => owner.ChangeCategoryLevelAsync(Category, value, token));

    partial void OnMutedChanged(bool value) =>
        owner.Queue(this, nameof(Muted), token => owner.ChangeCategoryMuteAsync(Category, value, token));

    public void Update(MixControls controls, MixLevel balance)
    {
        if (!owner.IsPending(this, nameof(Volume)))
            Volume = controls.Volume.Value * 100d;
        if (!owner.IsPending(this, nameof(Muted)))
            Muted = controls.IsMuted;
        var gain = MixingPolicy.GetChatMixMultiplier(Category, balance);
        Attenuation = controls.IsMuted ? "Category muted" :
            gain < 1f ? $"Effective {controls.Volume.Value * gain:P0}" : null;
    }

    public void SetApplications(IReadOnlyList<ApplicationStrip> expected)
    {
        for (var index = Applications.Count - 1; index >= 0; index--)
        {
            if (!expected.Contains(Applications[index]))
                Applications.RemoveAt(index);
        }

        for (var index = 0; index < expected.Count; index++)
        {
            var current = Applications.IndexOf(expected[index]);
            if (current < 0)
                Applications.Insert(index, expected[index]);
            else if (current != index)
                Applications.Move(current, index);
        }
    }
}

internal sealed partial class ApplicationStrip : ObservableObject
{
    private readonly MixerViewModel owner;
    private readonly ApplicationIcons icons;
    private readonly MixApplicationId id;
    private readonly string? executable;
    private readonly string fallbackName;
    private readonly Dictionary<string, long> attemptedIcons = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyList<MixedSession> currentSessions = [];

    public ApplicationStrip(MixerViewModel owner, ApplicationIcons icons, MixedSession first)
    {
        this.owner = owner;
        this.icons = icons;
        id = first.ApplicationId;
        executable = first.Session.Identity?.ExecutableName ?? first.Session.ExecutableName;
        var metadata = first.Session.Identity ?? ApplicationIdentityResolver.Resolve(first.Session.ProcessId,
            processName: executable, isSystemSounds: first.Session.IsSystemSounds);
        fallbackName = metadata.DisplayName;
        name = first.DisplayName ?? fallbackName;
        Kind = metadata.Kind;
        category = first.Category;
    }

    [ObservableProperty]
    private string name;
    public MeterViewModel Meter { get; } = new();
    public ApplicationIdentityKind Kind { get; }
    public bool CanReassign => executable is not null;
    public bool CanMove => executable is not null;

    [ObservableProperty]
    private ImageSource? icon;

    [ObservableProperty]
    private double volume;

    [ObservableProperty]
    private bool muted;

    [ObservableProperty]
    private string sessionSummary = "";

    [ObservableProperty]
    private string effectiveVolumeSummary = "";

    [ObservableProperty]
    private ApplicationCategory category;

    [ObservableProperty]
    private bool detailsOpen;

    [ObservableProperty]
    private bool showTechnicalDetails;

    [ObservableProperty]
    private string? details;

    partial void OnVolumeChanged(double value) =>
        owner.Queue(this, nameof(Volume), token => owner.ChangeApplicationLevelAsync(id, value, token));

    partial void OnMutedChanged(bool value) =>
        owner.Queue(this, nameof(Muted), token => owner.ChangeApplicationMuteAsync(id, value, token));

    [RelayCommand(CanExecute = nameof(CanMove))]
    private void MoveToCategory(ApplicationCategory? value) => Reassign(value);

    [RelayCommand(CanExecute = nameof(CanMove))]
    private void ResetClassification() => Reassign(null);

    [RelayCommand]
    private void ResetVolume() => Volume = 100;

    [RelayCommand]
    private void ToggleDetails()
    {
        DetailsOpen = !DetailsOpen;
        if (DetailsOpen)
            RefreshDetails();
    }

    partial void OnShowTechnicalDetailsChanged(bool value)
    {
        DetailsOpen = value;
        if (value)
            RefreshDetails();
    }

    private void Reassign(ApplicationCategory? value)
    {
        if (executable is not null)
            owner.Queue(this, nameof(Category), token => owner.ReassignAsync(executable, value, token));
    }

    public void Update(MixedSession member, IReadOnlyList<MixedSession> sessions)
    {
        Name = member.DisplayName ?? fallbackName;
        if (!owner.IsPending(this, nameof(Volume)))
            Volume = member.Application.Volume.Value * 100d;
        if (!owner.IsPending(this, nameof(Muted)))
            Muted = member.Application.IsMuted;
        Category = member.Category;
        currentSessions = sessions;
        SessionSummary = sessions.Count == 1 ? "1 session" : $"{sessions.Count} sessions";
        var low = (int)Math.Round(sessions.Min(item => item.Effective.Volume.Value) * 100);
        var high = (int)Math.Round(sessions.Max(item => item.Effective.Volume.Value) * 100);
        EffectiveVolumeSummary = low == high ? $"{low}%" : $"{low}–{high}%";
        if (DetailsOpen)
            RefreshDetails();

        if (Icon is null)
        {
            foreach (var session in sessions)
            {
                if (session.Session.Identity is not { Kind: not ApplicationIdentityKind.SystemSounds } identity)
                    continue;
                var source = ApplicationIcons.GetSourceKey(identity);
                var now = Environment.TickCount64;
                if (attemptedIcons.TryGetValue(source, out var previous) && now - previous < 30_000)
                    continue;
                if (attemptedIcons.Count >= 16)
                    attemptedIcons.Remove(attemptedIcons.MinBy(entry => entry.Value).Key);
                attemptedIcons[source] = now;
                _ = LoadIconAsync(identity);
            }
        }
    }

    private void RefreshDetails()
    {
        Details = string.Join(Environment.NewLine + Environment.NewLine, currentSessions.Select(item =>
        {
            var session = item.Session;
            return $"{session.Identity?.ProcessName ?? session.ExecutableName ?? Name} · PID {session.ProcessId} · {session.State}\n" +
                $"{session.Identity?.ExecutablePath ?? "Executable path unavailable"}\n" +
                $"Effective level {item.Effective.Volume.Value:P0}{(item.Effective.IsMuted ? " · Muted" : "")}\n" +
                $"Session {session.Key.InstanceId}";
        }));
    }

    private async Task LoadIconAsync(ApplicationMetadata identity)
    {
        var image = await icons.GetAsync(identity);
        if (image is not null && Icon is null)
            Icon = image;
    }
}
