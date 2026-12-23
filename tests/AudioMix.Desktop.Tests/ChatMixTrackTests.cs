using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AudioMix.Core;
using AudioMix.Desktop;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Xunit;

namespace AudioMix.Desktop.Tests;

public sealed class ChatMixTrackTests
{
    [Fact]
    public async Task BothMixersRenderAndApplyAllFivePhysicalPositions()
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                VerifyWindows();
                completion.SetResult();
            }
            catch (Exception exception)
            {
                completion.SetException(exception);
            }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        await completion.Task.WaitAsync(TimeSpan.FromSeconds(30));
    }

    private static void VerifyWindows()
    {
        var application = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        application.Resources.Source = new Uri("/AudioMix;component/MixerTheme.xaml", UriKind.Relative);
        var state = new SampleMixer();
        var full = new MainWindow { DataContext = state, ShowActivated = false, Left = -1600, Top = 30,
            WindowStartupLocation = WindowStartupLocation.Manual };
        var quick = new QuickMixerWindow { DataContext = state, ShowActivated = false, Left = -450, Top = 30,
            WindowStartupLocation = WindowStartupLocation.Manual };
        Window[] windows = [full, quick];
        try
        {
            foreach (var window in windows)
                window.Show();
            Layout(windows);
            var sliders = windows.Select(window => Assert.Single(Descendants(window)
                .OfType<MixerSlider>(), slider => slider.ShowBalanceRail)).ToArray();

            (int Position, float ChatGain, float GameGain)[] cases =
                [(0, 0, 1), (25, 0.5f, 1), (50, 1, 1), (75, 1, 0.5f), (100, 1, 0)];
            foreach (var (position, chatGain, gameGain) in cases)
            {
                foreach (var slider in sliders)
                {
                    var track = (Track)slider.Template.FindName("PART_Track", slider);
                    var halfThumb = track.Thumb.ActualWidth / 2;
                    var pointerX = halfThumb + (track.ActualWidth - 2 * halfThumb) * position / 100;
                    var positionFromPointer = track.ValueFromPoint(new Point(pointerX, track.ActualHeight / 2));
                    AssertNear(position, positionFromPointer);
                    // This is the native Track mapping used by click-to-position.
                    slider.SetCurrentValue(RangeBase.ValueProperty, Math.Round(positionFromPointer));
                    Layout(windows);
                    Assert.Equal(100d - position, state.Balance);
                    foreach (var synchronized in sliders)
                        VerifyTrack(synchronized, position);
                }

                var storedGameBalance = new MixLevel((float)(state.Balance / 100));
                Assert.Equal(chatGain, MixingPolicy.GetChatMixMultiplier(ApplicationCategory.Chat, storedGameBalance), 5);
                Assert.Equal(gameGain, MixingPolicy.GetChatMixMultiplier(ApplicationCategory.Game, storedGameBalance), 5);
                foreach (var window in windows)
                {
                    var labels = Descendants(window).OfType<TextBlock>().ToArray();
                    Assert.Contains(labels, label => label.Text == $"{position}%" &&
                        AutomationProperties.GetName(label) == $"Chat balance {position}%");
                    Assert.Contains(labels, label => label.Text == $"{100 - position}%" &&
                        AutomationProperties.GetName(label) == $"Game balance {100 - position}%");
                }

                if (position is 25 or 50 or 75 &&
                    Environment.GetEnvironmentVariable("AUDIOMIX_CHATMIX_SCREENSHOTS") is { Length: > 0 } directory)
                {
                    SaveScreenshot(full, directory, $"full-mixer-{position}.png");
                    SaveScreenshot(quick, directory, $"quick-mixer-{position}.png");
                }
            }

            foreach (var window in windows)
            {
                state.Balance = 25;
                Layout(windows);
                var reset = Assert.Single(Descendants(window).OfType<Button>(), button => Equals(button.Content, "Reset"));
                var provider = (IInvokeProvider)new ButtonAutomationPeer(reset).GetPattern(PatternInterface.Invoke);
                provider.Invoke();
                Layout(windows);
                Assert.Equal(50d, state.Balance);
                foreach (var slider in sliders)
                    VerifyTrack(slider, 50);
            }
        }
        finally
        {
            quick.Close();
            full.Close();
            application.Shutdown();
        }
    }

    private static void VerifyTrack(MixerSlider slider, int position)
    {
        var colors = (ProgressBar)slider.Template.FindName("BalanceColors", slider);
        var rail = (Grid)colors.Template.FindName("PART_Track", colors);
        var chat = (Border)colors.Template.FindName("PART_Indicator", colors);
        var track = (Track)slider.Template.FindName("PART_Track", slider);
        var marker = (Border)slider.Template.FindName("BalanceMidpoint", slider);
        var thumb = track.Thumb;
        var railOrigin = rail.TranslatePoint(new Point(0, 0), slider);
        var thumbCenter = thumb.TranslatePoint(new Point(thumb.ActualWidth / 2, thumb.ActualHeight / 2), slider);

        Assert.True(slider.IsMoveToPointEnabled);
        Assert.Equal(42d, slider.ActualHeight);
        Assert.Equal(36d, thumb.ActualWidth);
        Assert.Equal((double)position, slider.Value);
        Assert.True(rail.ActualWidth > 80);
        Assert.Same(slider.FindResource("Lavender"), chat.Background);
        Assert.Same(slider.FindResource("Mint"), rail.Background);
        AssertNear(rail.ActualWidth * position / 100, chat.ActualWidth);
        AssertNear(railOrigin.X, chat.TranslatePoint(new Point(0, 0), slider).X);
        AssertNear(railOrigin.X + chat.ActualWidth, thumbCenter.X);
        AssertNear(railOrigin.Y + rail.ActualHeight / 2, thumbCenter.Y);
        AssertNear(railOrigin.X + rail.ActualWidth / 2,
            marker.TranslatePoint(new Point(marker.ActualWidth / 2, 0), slider).X);
        Assert.Equal(Visibility.Collapsed, ((Border)slider.Template.FindName("Rail", slider)).Visibility);
    }

    private static void AssertNear(double expected, double actual) =>
        Assert.InRange(Math.Abs(expected - actual), 0, 1);

    private static void Layout(Window[] windows)
    {
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        foreach (var window in windows)
            window.UpdateLayout();
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            yield return child;
            foreach (var nested in Descendants(child))
                yield return nested;
        }
    }

    private static void SaveScreenshot(Window window, string directory, string name)
    {
        Directory.CreateDirectory(directory);
        var content = (FrameworkElement)window.Content;
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(content.ActualWidth),
            (int)Math.Ceiling(content.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(content);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(Path.Combine(directory, name));
        encoder.Save(stream);
    }
}

public sealed partial class SampleMixer : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(GameBalancePercent))]
    [NotifyPropertyChangedFor(nameof(ChatBalancePercent))]
    private double balance = 50;

    public int GameBalancePercent => (int)Math.Round(Balance);
    public int ChatBalancePercent => 100 - GameBalancePercent;
    public bool Ready => true;
    public string EngineStatus => "Sample playback";
    public bool CanSetMasterVolume => true;
    public double MasterVolume { get; set; } = 72;
    public SampleCategory[] Categories { get; } =
    [
        new(ApplicationCategory.Game, "\uE7FC"), new(ApplicationCategory.Chat, "\uE8BD"),
        new(ApplicationCategory.Media, "\uE768"), new(ApplicationCategory.System, "\uE7F4"),
        new(ApplicationCategory.Other, "\uE10C")
    ];

    [RelayCommand]
    private void ResetBalance() => Balance = 50;
}

public sealed record SampleCategory(ApplicationCategory Category, string Glyph)
{
    public string Name => Category.ToString();
    public double Volume { get; set; } = 80;
    public bool Muted { get; set; }
    public object[] Applications { get; } = [];
}
