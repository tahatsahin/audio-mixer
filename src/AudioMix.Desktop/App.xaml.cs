using System.Windows;
using AudioMix.Application;
using AudioMix.Infrastructure.Windows;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace AudioMix.Desktop;

public partial class App : System.Windows.Application
{
    private Mutex? mixerHost;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var meterHz = 25;
        if (e.Args.Length > 0 &&
            (e.Args is not ["--meter-hz", var rate] || !int.TryParse(rate, out meterHz) || meterHz is < 5 or > 30))
        {
            MessageBox.Show("Use --meter-hz followed by a number from 5 to 30.", "AudioMix",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            Shutdown(2);
            return;
        }

        mixerHost = MixerHost.TryAcquire();
        if (mixerHost is null)
        {
            MessageBox.Show("AudioMix is already mixing in this Windows session.", "AudioMix",
                MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown(1);
            return;
        }

        var engine = new WindowsAudioEngine();
        var preferences = new JsonClassificationPreferences(JsonClassificationPreferences.DefaultPath);
        var mixer = new AudioMixer(engine, new SessionClassification(preferences));
        var viewModel = new MixerViewModel(engine, mixer, preferences, new ApplicationIcons(), engine, meterHz);

        var window = new MainWindow { DataContext = viewModel };
        void UpdateMeterVisibility() =>
            viewModel.SetMeterVisibility(window.IsVisible && window.WindowState != WindowState.Minimized);

        window.Closed += async (_, _) =>
        {
            try
            {
                await viewModel.StopAsync();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or
                COMException or InvalidOperationException)
            {
                MessageBox.Show(ex.Message, "AudioMix could not restore application levels",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                mixer.Dispose();
                await engine.DisposeAsync();
                Shutdown();
            }
        };
        MainWindow = window;
        window.Show();
        viewModel.Start();
        window.IsVisibleChanged += (_, _) => UpdateMeterVisibility();
        window.StateChanged += (_, _) => UpdateMeterVisibility();
        UpdateMeterVisibility();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        mixerHost?.Dispose();
        base.OnExit(e);
    }
}
