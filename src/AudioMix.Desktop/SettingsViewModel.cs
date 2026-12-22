using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using AudioMix.Application;
using AudioMix.Core;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AudioMix.Desktop;

internal sealed partial class SettingsViewModel : ObservableObject, IDisposable
{
    private readonly SettingsSession session;
    private readonly MixerViewModel mixer;
    private readonly JsonClassificationPreferences overrides;
    private readonly Func<string, bool> confirm;
    private HotkeyPreferences? loadedHotkeys;

    public SettingsViewModel(SettingsSession session, MixerViewModel mixer,
        JsonClassificationPreferences overrides, Func<string, bool> confirm)
    {
        this.session = session;
        this.mixer = mixer;
        this.overrides = overrides;
        this.confirm = confirm;
        session.Changed += SettingsChanged;
        mixer.PropertyChanged += MixerChanged;
        LoadHotkeys();
    }

    private DesktopSettings Current => session.Value;
    public string? Warning => session.Warning;
    public bool StartWithWindows
    {
        get => Current.StartWithWindows;
        set
        {
            if (value == Current.StartWithWindows)
                return;
            if (!session.CanSave)
            {
                Status = "Startup registration cannot be changed while settings are read-only.";
                OnPropertyChanged();
                return;
            }
            try
            {
                WindowsStartup.SetEnabled(value);
                Change(s => s with { StartWithWindows = value });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.Security.SecurityException)
            {
                Status = ex.Message;
                OnPropertyChanged();
            }
        }
    }

    public bool StartMinimized { get => Current.StartMinimized; set => Change(s => s with { StartMinimized = value }); }
    public bool MinimizeToTray { get => Current.MinimizeToTray; set => Change(s => s with { MinimizeToTray = value }); }
    public bool CloseToTray { get => Current.CloseToTray; set => Change(s => s with { CloseToTray = value }); }
    public TrayRightClickAction TrayRightClick { get => Current.TrayRightClick; set => Change(s => s with { TrayRightClick = value }); }
    public sealed record TrayOption(TrayRightClickAction Mode, string Name);
    public IReadOnlyList<TrayOption> TrayOptions { get; } =
    [
        new(TrayRightClickAction.QuickMixer, "Open Quick Mixer"),
        new(TrayRightClickAction.ContextMenu, "Open traditional context menu")
    ];
    public bool ActivateExistingInstance { get => Current.ActivateExistingInstance; set => Change(s => s with { ActivateExistingInstance = value }); }
    public bool ConfirmExit { get => Current.ConfirmExit; set => Change(s => s with { ConfirmExit = value }); }
    public bool Compact
    {
        get => Current.Compact;
        set { Change(s => s with { Compact = value }); mixer.ApplyAppearance(); }
    }
    public bool ShowInactive
    {
        get => Current.ShowInactive;
        set { Change(s => s with { ShowInactive = value }); mixer.ApplyAppearance(); }
    }
    public bool ShowTechnicalDetails
    {
        get => Current.ShowTechnicalDetails;
        set { Change(s => s with { ShowTechnicalDetails = value }); mixer.ApplyAppearance(); }
    }

    public sealed record ExitOption(MixerExitBehavior Mode, string Name)
    {
        public override string ToString() => Name;
    }
    public IReadOnlyList<ExitOption> ExitOptions { get; } =
    [
        new(MixerExitBehavior.RemoveMixEffects, "Remove category and ChatMix effects"),
        new(MixerExitBehavior.RestoreOriginal, "Restore original session levels"),
        new(MixerExitBehavior.LeaveOutput, "Leave current session output")
    ];
    public MixerExitBehavior ExitBehavior { get => Current.ExitBehavior; set => Change(s => s with { ExitBehavior = value }); }

    public IReadOnlyList<MixerViewModel.EndpointOption> Endpoints
    {
        get
        {
            var devices = mixer.EndpointOptions.Where(option => option.Id.Length > 0).ToList();
            if (Current.PreferredEndpointId is { } id && !devices.Any(option => option.Id == id))
                devices.Add(new(id, "Saved endpoint (disconnected)"));
            return devices;
        }
    }

    public string? PreferredEndpoint
    {
        get => Current.PreferredEndpointId;
        set
        {
            if (value is null || value == Current.PreferredEndpointId)
                return;
            Change(s => s with { PreferredEndpointId = value });
            if (!FollowDefault)
                mixer.SelectedEndpointKey = value;
        }
    }

    public bool FollowDefault
    {
        get => Current.FollowDefault;
        set
        {
            if (value == Current.FollowDefault)
                return;
            var id = PreferredEndpoint ?? mixer.ConnectedEndpoints.FirstOrDefault()?.Id;
            if (!value && id is null)
            {
                Status = "Select a preferred endpoint first.";
                OnPropertyChanged();
                return;
            }
            Change(s => s with { FollowDefault = value, PreferredEndpointId = id });
            mixer.SelectedEndpointKey = value ? "" : id;
        }
    }

    public IReadOnlyList<int> MeterRates => mixer.MeterRates;
    public int MeterRate { get => mixer.MeterRefreshRate; set => mixer.MeterRefreshRate = value; }
    public string DiagnosticText => string.Join(Environment.NewLine,
        $"AudioMix {typeof(App).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]}",
        $"Audio engine: {mixer.EngineStatus}",
        $"Active sessions on monitored endpoint: {mixer.ActiveSessionCount}",
        $"Monitored playback: {mixer.OutputDevice}",
        $"Windows playback default: {mixer.WindowsPlaybackDefault}",
        $"Windows communications default: {mixer.WindowsCommunicationsDefault}",
        $"Connected playback endpoints: {string.Join(", ", mixer.ConnectedEndpoints.Select(d => d.Name))}",
        $"Configuration: {session.ConfigurationPath}",
        $"Classification overrides: {JsonClassificationPreferences.DefaultPath}",
        $"Log: {session.LogPath}",
        string.Join(Environment.NewLine, session.HotkeyWarnings),
        mixer.Error is { } error ? $"Audio error: {error}" : "");
    public ObservableCollection<OverrideRow> Overrides { get; } = [];
    public ObservableCollection<HotkeyRow> Hotkeys { get; } = [];
    public string HotkeyWarnings => string.Join(Environment.NewLine, session.HotkeyWarnings);
    public IReadOnlyList<ApplicationCategory> Categories { get; } = Enum.GetValues<ApplicationCategory>();

    [ObservableProperty]
    private string? status;

    [ObservableProperty]
    private string balanceStepText = "";

    [ObservableProperty]
    private bool shortcutFeedback;

    private void LoadHotkeys()
    {
        loadedHotkeys = Current.Hotkeys;
        BalanceStepText = loadedHotkeys.BalanceStepPercent.ToString();
        ShortcutFeedback = loadedHotkeys.ShowChatMixFeedback;
        Hotkeys.Clear();
        foreach (var action in Enum.GetValues<HotkeyAction>())
            Hotkeys.Add(new HotkeyRow(action, loadedHotkeys.Bindings.GetValueOrDefault(action) ?? ""));
    }

    [RelayCommand]
    private void ApplyHotkeys()
    {
        if (!int.TryParse(BalanceStepText, out var step) || step is < 1 or > 50)
        {
            Status = "Enter a ChatMix step from 1 to 50.";
            return;
        }

        var bindings = new Dictionary<HotkeyAction, string>();
        var assigned = new Dictionary<HotkeyChord, string>();
        foreach (var row in Hotkeys)
        {
            if (string.IsNullOrWhiteSpace(row.Shortcut))
                continue;
            if (!HotkeyChord.TryParse(row.Shortcut, out var chord))
            {
                Status = $"{row.Label}: enter a shortcut such as Ctrl+Alt+G, or leave it blank.";
                return;
            }
            if (!assigned.TryAdd(chord, row.Label))
            {
                Status = $"{chord} is assigned to both {assigned[chord]} and {row.Label}.";
                return;
            }
            bindings.Add(row.Action, chord.ToString());
        }

        Change(s => s with
        {
            Hotkeys = new HotkeyPreferences { Bindings = bindings, BalanceStepPercent = step,
                ShowChatMixFeedback = ShortcutFeedback }
        });
        Status = session.HotkeyWarnings.Count > 0 ? "Some shortcuts could not register." : "Shortcuts applied.";
    }

    public async Task LoadOverridesAsync()
    {
        try
        {
            var rules = await overrides.LoadAsync();
            Overrides.Clear();
            foreach (var (name, category) in rules.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase))
                Overrides.Add(new OverrideRow(name, category));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Status = ex.Message;
        }
    }

    [RelayCommand]
    private async Task SaveOverrideAsync(OverrideRow? row)
    {
        if (row is not null)
            await EditOverridesAsync(() => overrides.SetOverrideAsync(row.Name, row.Category));
    }

    [RelayCommand]
    private async Task RemoveOverrideAsync(OverrideRow? row)
    {
        if (row is not null)
            await EditOverridesAsync(() => overrides.SetOverrideAsync(row.Name, null));
    }

    [RelayCommand]
    private async Task ResetOverridesAsync()
    {
        if (confirm("Remove all application category overrides and return to automatic classification?"))
            await EditOverridesAsync(() => overrides.ResetAllAsync());
    }

    private async Task EditOverridesAsync(Func<Task> edit)
    {
        try
        {
            await edit();
            Status = null;
            mixer.RefreshClassification();
            await LoadOverridesAsync();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Status = ex.Message;
        }
    }

    [RelayCommand]
    private void ResetMixer()
    {
        if (confirm("Reset application and category volumes, mute preferences, and ChatMix balance?"))
            mixer.ResetMixer();
    }

    [RelayCommand]
    private void ResetDesktopPreferences()
    {
        if (!session.CanSave || !confirm("Restore default desktop preferences? Mixer levels and classification overrides will be kept."))
            return;

        try
        {
            if (Current.StartWithWindows)
                WindowsStartup.SetEnabled(false);
            Change(s => new DesktopSettings { Mixer = s.Mixer, Window = s.Window });
            mixer.SelectedEndpointKey = "";
            mixer.MeterRefreshRate = 25;
            mixer.ApplyAppearance();
            Status = "Desktop preferences reset.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.Security.SecurityException)
        {
            Status = ex.Message;
        }
    }

    [RelayCommand]
    private void CopyDiagnostics()
    {
        try { Clipboard.SetText(DiagnosticText); Status = "Diagnostic information copied."; }
        catch (ExternalException ex) { Status = ex.Message; }
    }

    private void Change(Func<DesktopSettings, DesktopSettings> update) => session.Change(update);
    private void SettingsChanged()
    {
        if (!ReferenceEquals(loadedHotkeys, Current.Hotkeys))
            LoadHotkeys();
        OnPropertyChanged(string.Empty);
    }
    private void MixerChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(MixerViewModel.EndpointOptions))
            OnPropertyChanged(nameof(Endpoints));
        if (args.PropertyName == nameof(MixerViewModel.MeterRefreshRate))
            OnPropertyChanged(nameof(MeterRate));
        OnPropertyChanged(nameof(DiagnosticText));
    }

    public void Dispose()
    {
        session.Changed -= SettingsChanged;
        mixer.PropertyChanged -= MixerChanged;
    }

    public sealed class OverrideRow(string name, ApplicationCategory category)
    {
        public string Name { get; } = name;
        public ApplicationCategory Category { get; set; } = category;
    }

    public sealed class HotkeyRow(HotkeyAction action, string shortcut)
    {
        public HotkeyAction Action { get; } = action;
        public string Label => HotkeyPreferences.ActionName(Action);
        public string Shortcut { get; set; } = shortcut;
    }
}
