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
    IAudioMeterSource meterSource, int meterHz)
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

    public IReadOnlyList<CategoryStrip> Categories { get; private set; } = [];

    [ObservableProperty]
    private string outputDevice = "Detecting output…";

    [ObservableProperty]
    private string outputDevices = "";

    [ObservableProperty]
    private string? error;

    [ObservableProperty]
    private bool ready;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ChatBalancePercent))]
    [NotifyPropertyChangedFor(nameof(GameBalancePercent))]
    private double balance = 50;

    [ObservableProperty]
    private int chatGainPercent = 100;

    [ObservableProperty]
    private int gameGainPercent = 100;

    public int GameBalancePercent => (int)Math.Round(Balance);
    public int ChatBalancePercent => 100 - GameBalancePercent;

    [RelayCommand]
    private void ResetBalance() => Balance = 50;

    public void Start()
    {
        meterTimer.Tick += MeterTick;
        Categories = Enum.GetValues<ApplicationCategory>().Select(category => new CategoryStrip(this, category)).ToArray();
        OnPropertyChanged(nameof(Categories));
        worker = RunAsync(lifetime.Token);
        monitor = MonitorAsync(lifetime.Token);
        updates.Writer.TryWrite(true);
    }

    public void SetMeterVisibility(bool visible)
    {
        meterWindowVisible = visible;
        UpdateMeterPolling();
    }

    private void UpdateMeterPolling()
    {
        var enabled = meterWindowVisible && meterTopology.Count > 0;
        meterSampler.SetVisible(enabled);
        if (enabled)
            meterTimer.Start();
        else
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
            var frame = await meterSampler.SampleAsync(() => meterTopology);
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

    public async Task StopAsync()
    {
        SetMeterVisibility(false);
        meterTimer.Tick -= MeterTick;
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
            await mixer.RestoreApplicationLevelsAsync();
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
                }
                Error = ex.Message;
            }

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
            meterTopology = snapshot.Sessions;
            Ready = true;
            Error = snapshot.Errors.LastOrDefault();
            OutputDevice = snapshot.Devices.FirstOrDefault(device => device.IsDefault)?.Name ??
                (snapshot.Devices.Count == 0 ? "No playback devices" : "No default playback device");
            OutputDevices = string.Join(Environment.NewLine, snapshot.Devices.Select(device =>
                device.IsDefault ? $"{device.Name} (default)" : device.Name));
            if (!IsPending(this, nameof(Balance)))
                Balance = snapshot.Balance.Value * 100d;
            ChatGainPercent = (int)Math.Round(100 * MixingPolicy.GetChatMixMultiplier(ApplicationCategory.Chat, snapshot.Balance));
            GameGainPercent = (int)Math.Round(100 * MixingPolicy.GetChatMixMultiplier(ApplicationCategory.Game, snapshot.Balance));

            var groups = snapshot.Sessions.GroupBy(session => session.ApplicationId).ToArray();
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
                strip.Update(member, group, group.Count());
            }

            foreach (var category in Categories)
            {
                category.Update(snapshot.Categories.GetValueOrDefault(category.Category, MixControls.Default));
                var rows = groups.Where(group => group.First().Category == category.Category)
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

    private static MixLevel ToLevel(double percent) => new((float)(percent / 100));
}

internal sealed partial class CategoryStrip(MixerViewModel owner, ApplicationCategory category) : ObservableObject
{
    public ApplicationCategory Category { get; } = category;
    public string Name => Category.ToString();
    public string Accent => Category switch
    {
        ApplicationCategory.Game => "#5FE1BD",
        ApplicationCategory.Chat => "#A998FF",
        ApplicationCategory.Media => "#77BCFA",
        ApplicationCategory.System => "#F2C583",
        _ => "#AAB4C8"
    };

    public ObservableCollection<ApplicationStrip> Applications { get; } = [];
    public MeterViewModel Meter { get; } = new();

    [ObservableProperty]
    private double volume = 100;

    [ObservableProperty]
    private bool muted;

    partial void OnVolumeChanged(double value) =>
        owner.Queue(this, nameof(Volume), token => owner.ChangeCategoryLevelAsync(Category, value, token));

    partial void OnMutedChanged(bool value) =>
        owner.Queue(this, nameof(Muted), token => owner.ChangeCategoryMuteAsync(Category, value, token));

    public void Update(MixControls controls)
    {
        if (!owner.IsPending(this, nameof(Volume)))
            Volume = controls.Volume.Value * 100d;
        if (!owner.IsPending(this, nameof(Muted)))
            Muted = controls.IsMuted;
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
    public sealed record CategoryOption(ApplicationCategory? Category, string Label)
    {
        public override string ToString() => Label;
    }

    private static readonly IReadOnlyList<CategoryOption> Options =
        [new(null, "Automatic"), .. Enum.GetValues<ApplicationCategory>().Select(value => new CategoryOption(value, value.ToString()))];

    private readonly MixerViewModel owner;
    private readonly ApplicationIcons icons;
    private readonly MixApplicationId id;
    private readonly string? executable;
    private readonly HashSet<string> attemptedIcons = new(StringComparer.OrdinalIgnoreCase);

    public ApplicationStrip(MixerViewModel owner, ApplicationIcons icons, MixedSession first)
    {
        this.owner = owner;
        this.icons = icons;
        id = first.ApplicationId;
        executable = first.Session.Identity?.ExecutableName ?? first.Session.ExecutableName;
        var metadata = first.Session.Identity ?? ApplicationIdentityResolver.Resolve(first.Session.ProcessId,
            processName: executable, isSystemSounds: first.Session.IsSystemSounds);
        Name = metadata.DisplayName;
        Kind = metadata.Kind;
        selectedCategory = OptionFor(first.Category);
    }

    public string Name { get; }
    public MeterViewModel Meter { get; } = new();
    public ApplicationIdentityKind Kind { get; }
    public bool CanReassign => executable is not null;
    public IReadOnlyList<CategoryOption> AvailableCategories => Options;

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
    private CategoryOption? selectedCategory;

    partial void OnVolumeChanged(double value) =>
        owner.Queue(this, nameof(Volume), token => owner.ChangeApplicationLevelAsync(id, value, token));

    partial void OnMutedChanged(bool value) =>
        owner.Queue(this, nameof(Muted), token => owner.ChangeApplicationMuteAsync(id, value, token));

    partial void OnSelectedCategoryChanged(CategoryOption? value)
    {
        if (executable is not null && value is not null)
            owner.Queue(this, nameof(SelectedCategory), token => owner.ReassignAsync(executable, value.Category, token));
    }

    public void Update(MixedSession member, IEnumerable<MixedSession> sessions, int sessionCount)
    {
        if (!owner.IsPending(this, nameof(Volume)))
            Volume = member.Application.Volume.Value * 100d;
        if (!owner.IsPending(this, nameof(Muted)))
            Muted = member.Application.IsMuted;
        if (!owner.IsPending(this, nameof(SelectedCategory)))
            SelectedCategory = OptionFor(member.Category);
        SessionSummary = sessionCount == 1 ? "1 session" : $"{sessionCount} sessions";
        var low = (int)Math.Round(sessions.Min(item => item.Effective.Volume.Value) * 100);
        var high = (int)Math.Round(sessions.Max(item => item.Effective.Volume.Value) * 100);
        EffectiveVolumeSummary = low == high ? $"{low}%" : $"{low}–{high}%";

        if (Icon is null)
        {
            foreach (var session in sessions)
            {
                if (session.Session.Identity is { } identity &&
                    ApplicationIcons.GetSourceKey(identity) is { } source && attemptedIcons.Add(source))
                    _ = LoadIconAsync(identity);
            }
        }
    }

    private static CategoryOption OptionFor(ApplicationCategory category) =>
        Options.First(option => option.Category == category);

    private async Task LoadIconAsync(ApplicationMetadata identity)
    {
        var image = await icons.GetAsync(identity);
        if (image is not null && Icon is null)
            Icon = image;
    }
}
