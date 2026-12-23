using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Threading;
using System.ComponentModel;
using System.Windows;
using AudioMix.Application;
using AudioMix.Infrastructure.Windows;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace AudioMix.Desktop;

public partial class App : System.Windows.Application
{
    private const string ActivateEventName = "AudioMix.ActivateDesktop";
    private Mutex? mixerHost;
    private EventWaitHandle? activateEvent;
    private RegisteredWaitHandle? activationWait;
    private Forms.NotifyIcon? tray;
    private System.Drawing.Icon? trayIcon;
    private Forms.ContextMenuStrip? trayMenu;
    private WindowsHotkeys? hotkeys;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        if (e.Args is ["--verify-portable-package"])
        {
            // Exercise the packaged WPF resources without opening Core Audio or user preferences.
            using var icon = LoadTrayIcon();
            var smokeWindow = new MainWindow();
            smokeWindow.Close();
            Shutdown(0);
            return;
        }

        int? meterOverride = null;
        if (e.Args.Length > 0)
        {
            if (e.Args is not ["--meter-hz", var rate] || !int.TryParse(rate, out var value) || value is < 5 or > 30)
            {
                MessageBox.Show("Use --meter-hz followed by a number from 5 to 30.", "AudioMix",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                Shutdown(2);
                return;
            }
            meterOverride = value;
        }

        mixerHost = MixerHost.TryAcquire();
        if (mixerHost is null)
        {
            if (EventWaitHandle.TryOpenExisting(ActivateEventName, out var existing))
            {
                using (existing)
                    existing.Set();
            }
            else
                MessageBox.Show("AudioMix is already mixing in this Windows session.", "AudioMix");
            Shutdown(1);
            return;
        }

        activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName);
        var store = new JsonDesktopSettings(JsonDesktopSettings.DefaultPath);
        var configuration = new SettingsSession(store, await store.LoadAsync());
        configuration.Start();
        var initial = configuration.Value;
        var engine = new WindowsAudioEngine();
        var preferences = new JsonClassificationPreferences(JsonClassificationPreferences.DefaultPath);
        var selection = initial.FollowDefault ? PlaybackSelection.FollowDefault : new PlaybackSelection(initial.PreferredEndpointId);
        var classification = new SessionClassification(preferences, [new SteamGameProvider(WindowsSteamInstallation.FindRoots)]);
        var mixer = new AudioMixer(engine, classification, selection, initial.Mixer);
        var viewModel = new MixerViewModel(engine, mixer, preferences, new ApplicationIcons(configuration.Log), engine,
            meterOverride ?? initial.MeterRate, engine, configuration);

        var window = new MainWindow { DataContext = viewModel };
        RestoreWindow(window, initial.Window);
        var maximized = initial.Window?.Maximized == true;
        var exiting = false;
        var confirmingExit = false;
        var canClose = false;
        SettingsWindow? settingsWindow = null;
        QuickMixerWindow? quickMixer = null;
        (System.Drawing.Point Point, long Time)? popupDismissal = null;
        var dismissOnRightRelease = false;
        var shortcutFeedback = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        shortcutFeedback.Tick += (_, _) =>
        {
            shortcutFeedback.Stop();
            if (!exiting && configuration.Value.Hotkeys.ShowChatMixFeedback)
                tray?.ShowBalloonTip(2000, "AudioMix ChatMix",
                    $"Chat {viewModel.ChatBalancePercent}% · Game {viewModel.GameBalancePercent}%", Forms.ToolTipIcon.None);
        };
        HotkeyPreferences? registeredPreferences = null;

        void RefreshHotkeys()
        {
            var requested = configuration.Value.Hotkeys;
            if (ReferenceEquals(registeredPreferences, requested))
                return;
            registeredPreferences = requested;

            try
            {
                if (requested.Bindings.Count == 0 && hotkeys is null)
                {
                    configuration.ReportHotkeyWarnings([]);
                    return;
                }
                hotkeys ??= new WindowsHotkeys(action => PerformShortcut(action, fromHotkey: true));
                configuration.ReportHotkeyWarnings(hotkeys.Apply(requested));
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
            {
                configuration.ReportHotkeyWarnings([$"Global shortcuts are unavailable. {ex.Message}"]);
            }
        }

        void SavePlacement()
        {
            if (window.WindowState != WindowState.Minimized)
                maximized = window.WindowState == WindowState.Maximized;
            var bounds = window.RestoreBounds;
            if (!bounds.IsEmpty && bounds.Width >= window.MinWidth && bounds.Height >= window.MinHeight)
                configuration.UpdateWindow(new WindowPlacement(bounds.Left, bounds.Top, bounds.Width, bounds.Height, maximized));
        }

        void UpdateMeterVisibility() =>
            viewModel.SetMeterVisibility(window.IsVisible && window.WindowState != WindowState.Minimized);

        void ShowMixer()
        {
            if (exiting)
                return;
            quickMixer?.Dismiss();
            window.Show();
            if (window.WindowState == WindowState.Minimized)
                window.WindowState = maximized ? WindowState.Maximized : WindowState.Normal;
            window.Activate();
        }

        void PerformShortcut(HotkeyAction action, bool fromHotkey)
        {
            if (exiting)
                return;
            if (action == HotkeyAction.ToggleWindow)
            {
                if (window.IsVisible && window.WindowState != WindowState.Minimized)
                {
                    settingsWindow?.Close();
                    window.Hide();
                }
                else
                    ShowMixer();
                return;
            }

            var requested = configuration.Value.Hotkeys;
            var changed = viewModel.PerformAudioShortcut(action, requested.BalanceStepPercent);
            if (changed && fromHotkey && requested.ShowChatMixFeedback &&
                action is HotkeyAction.IncreaseGame or HotkeyAction.IncreaseChat or HotkeyAction.ResetChatMix)
            {
                shortcutFeedback.Stop();
                shortcutFeedback.Start();
            }
        }

        async void ShowSettings()
        {
            if (exiting)
                return;
            ShowMixer();
            if (settingsWindow is not null)
            {
                if (!settingsWindow.IsVisible)
                    settingsWindow.Show();
                settingsWindow.Activate();
                return;
            }

            var settings = new SettingsWindow { Owner = window };
            var model = new SettingsViewModel(configuration, viewModel, preferences,
                message => MessageBox.Show(settings, message, "AudioMix",
                    MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK);
            settings.DataContext = model;
            settings.Closed += (_, _) =>
            {
                model.Dispose();
                settingsWindow = null;
            };
            settingsWindow = settings;
            settings.Show();
            await model.LoadOverridesAsync();
        }

        PowerModeChangedEventHandler powerChanged = (_, change) =>
        {
            if (change.Mode == PowerModes.Resume)
                _ = window.Dispatcher.InvokeAsync(viewModel.RecoverAfterResume);
        };
        SystemEvents.PowerModeChanged += powerChanged;

        async Task ExitAsync(bool windowsEnding = false)
        {
            if (exiting || (!windowsEnding && confirmingExit))
                return;
            quickMixer?.Dismiss();
            if (!windowsEnding && configuration.Value.ConfirmExit)
            {
                confirmingExit = true;
                try
                {
                    if (MessageBox.Show("Exit AudioMix?", "AudioMix", MessageBoxButton.YesNo, MessageBoxImage.Question)
                        != MessageBoxResult.Yes || exiting)
                        return;
                }
                finally { confirmingExit = false; }
            }

            exiting = true;
            shortcutFeedback.Stop();
            quickMixer?.Close();
            configuration.Changed -= RefreshHotkeys;
            configuration.Changed -= RefreshTrayMenu;
            hotkeys?.Dispose();
            hotkeys = null;
            SavePlacement();
            SystemEvents.PowerModeChanged -= powerChanged;
            settingsWindow?.Close();
            window.Hide();

            try
            {
                // Commit pending preferences before attempting any device writes during shutdown.
                await configuration.FlushAsync();
                await viewModel.StopAsync(configuration.Value.ExitBehavior);
                await configuration.FlushAsync();
                configuration.Log(windowsEnding ? "Windows session ending." : "AudioMix exited normally.");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or
                COMException or InvalidOperationException)
            {
                configuration.Log($"AudioMix exit: {ex.Message}");
                if (!windowsEnding)
                    MessageBox.Show(ex.Message, "AudioMix could not finish cleanly",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                mixer.Dispose();
                try { await engine.DisposeAsync(); }
                finally
                {
                    canClose = true;
                    window.Close();
                    Shutdown();
                }
            }
        }

        window.SettingsRequested += ShowSettings;
        window.LocationChanged += (_, _) => SavePlacement();
        window.SizeChanged += (_, _) => SavePlacement();
        window.IsVisibleChanged += (_, _) => UpdateMeterVisibility();
        window.StateChanged += (_, _) =>
        {
            SavePlacement();
            if (window.WindowState == WindowState.Minimized && configuration.Value.MinimizeToTray)
                window.Hide();
            UpdateMeterVisibility();
        };
        window.Closing += (_, args) =>
        {
            if (canClose)
                return;

            args.Cancel = true;
            if (exiting)
                return;
            if (configuration.Value.CloseToTray)
            {
                settingsWindow?.Close();
                window.Hide();
            }
            else
                _ = Dispatcher.InvokeAsync(() => ExitAsync());
        };
        SessionEnding += (_, _) => _ = ExitAsync(windowsEnding: true);

        trayMenu = new Forms.ContextMenuStrip();
        trayMenu.Items.Add("Open mixer", null, (_, _) => ShowMixer());
        trayMenu.Items.Add(new Forms.ToolStripSeparator());
        var trayActions = new[] { HotkeyAction.IncreaseGame, HotkeyAction.IncreaseChat, HotkeyAction.ResetChatMix,
            HotkeyAction.ToggleGameMute, HotkeyAction.ToggleChatMute }.ToDictionary(action => action,
            action => trayMenu.Items.Add(HotkeyPreferences.ActionName(action), null,
                (_, _) => PerformShortcut(action, fromHotkey: false)));
        trayMenu.Opening += (_, _) =>
        {
            foreach (var item in trayActions.Values)
                item.Enabled = viewModel.Ready;
            foreach (var (action, category) in new[] { (HotkeyAction.ToggleGameMute, AudioMix.Core.ApplicationCategory.Game),
                         (HotkeyAction.ToggleChatMute, AudioMix.Core.ApplicationCategory.Chat) })
            {
                if (trayActions[action] is Forms.ToolStripMenuItem muteItem)
                    muteItem.Checked = viewModel.Categories.FirstOrDefault(strip => strip.Category == category)?.Muted == true;
            }
        };
        trayMenu.Items.Add(new Forms.ToolStripSeparator());
        trayMenu.Items.Add("Settings", null, (_, _) => ShowSettings());
        trayMenu.Items.Add("Exit", null, async (_, _) => await ExitAsync());
        trayIcon = LoadTrayIcon();
        tray = new Forms.NotifyIcon
        {
            Icon = trayIcon,
            Text = "AudioMix",
            Visible = true
        };

        void RefreshTrayMenu()
        {
            var menu = configuration.Value.TrayRightClick == TrayRightClickAction.ContextMenu ? trayMenu : null;
            if (tray!.ContextMenuStrip != menu)
            {
                quickMixer?.Dismiss();
                tray.ContextMenuStrip = menu;
            }
        }

        tray.MouseDown += (_, args) =>
        {
            if (args.Button != Forms.MouseButtons.Right || tray.ContextMenuStrip is not null)
                return;

            var pointer = Forms.Cursor.Position;
            var tolerance = Forms.SystemInformation.DoubleClickSize;
            // The Shell can deactivate the popup before delivering the icon's second press.
            dismissOnRightRelease = quickMixer is { IsVisible: true } || (popupDismissal is { } dismissal &&
                Environment.TickCount64 - dismissal.Time <= Forms.SystemInformation.DoubleClickTime &&
                Math.Abs(pointer.X - dismissal.Point.X) <= tolerance.Width &&
                Math.Abs(pointer.Y - dismissal.Point.Y) <= tolerance.Height);
            popupDismissal = null;
        };
        tray.MouseUp += (_, args) =>
        {
            if (exiting)
                return;
            if (args.Button == Forms.MouseButtons.Left)
            {
                ShowMixer();
                return;
            }
            if (args.Button != Forms.MouseButtons.Right || tray.ContextMenuStrip is not null)
                return;

            if (dismissOnRightRelease || quickMixer is { IsVisible: true })
            {
                dismissOnRightRelease = false;
                quickMixer?.Dismiss();
                popupDismissal = null;
                return;
            }

            if (quickMixer is null)
            {
                var popup = new QuickMixerWindow();
                quickMixer = popup;
                popup.FullMixerRequested += ShowMixer;
                popup.SettingsRequested += ShowSettings;
                popup.ExitRequested += () => _ = ExitAsync();
                popup.TrayAudioActionRequested += action => PerformShortcut(action, fromHotkey: false);
                popup.Dismissed += () =>
                {
                    if (popup.RightPressAtDeactivation is { } point)
                        popupDismissal = (point, Environment.TickCount64);
                };
                popup.Closed += (_, _) =>
                {
                    quickMixer = null;
                    popup.DataContext = null;
                };
            }
            quickMixer.DataContext = viewModel;
            quickMixer.ShowNear(Forms.Cursor.Position);
        };
        configuration.Changed += RefreshTrayMenu;
        RefreshTrayMenu();
        activationWait = ThreadPool.RegisterWaitForSingleObject(activateEvent, (_, _) =>
            _ = Dispatcher.InvokeAsync(() =>
            {
                if (configuration.Value.ActivateExistingInstance)
                    ShowMixer();
            }), null, Timeout.Infinite, executeOnlyOnce: false);

        MainWindow = window;
        if (initial.StartMinimized)
            window.WindowState = WindowState.Minimized;
        if (!(initial.StartMinimized && initial.MinimizeToTray))
            window.Show();
        viewModel.Start();
        configuration.Changed += RefreshHotkeys;
        RefreshHotkeys();
        UpdateMeterVisibility();
    }

    private static System.Drawing.Icon LoadTrayIcon()
    {
        using var stream = GetResourceStream(new Uri("/AudioMix;component/Assets/AudioMix.ico", UriKind.Relative)).Stream;
        return new System.Drawing.Icon(stream);
    }

    private static void RestoreWindow(Window window, WindowPlacement? placement)
    {
        if (placement is null)
            return;
        var screen = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        var proposed = new Rect(placement.Left, placement.Top, placement.Width, placement.Height);
        var intersection = Rect.Intersect(screen, proposed);
        if (!intersection.IsEmpty && intersection.Width >= 120 && intersection.Height >= 80)
        {
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = placement.Left;
            window.Top = placement.Top;
        }
        window.Width = Math.Min(placement.Width, Math.Max(window.MinWidth, screen.Width));
        window.Height = Math.Min(placement.Height, Math.Max(window.MinHeight, screen.Height));
        if (placement.Maximized)
            window.WindowState = WindowState.Maximized;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        hotkeys?.Dispose();
        activationWait?.Unregister(null);
        activateEvent?.Dispose();
        if (tray is not null)
        {
            tray.Visible = false;
            tray.Dispose();
        }
        trayIcon?.Dispose();
        trayMenu?.Dispose();
        mixerHost?.Dispose();
        base.OnExit(e);
    }
}
