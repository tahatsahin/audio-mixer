using System.Windows;
using AudioMix.Application;
using AudioMix.Infrastructure.Windows;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace AudioMix.Desktop;

public partial class App : System.Windows.Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var engine = new WindowsAudioEngine();
        var preferences = new JsonClassificationPreferences(JsonClassificationPreferences.DefaultPath);
        var mixer = new AudioMixer(engine, new SessionClassification(preferences));
        var viewModel = new MixerViewModel(engine, mixer, preferences, new ApplicationIcons());

        var window = new MainWindow { DataContext = viewModel };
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
    }
}
