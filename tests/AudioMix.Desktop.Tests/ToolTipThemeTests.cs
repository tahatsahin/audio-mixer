using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Xunit;

namespace AudioMix.Desktop.Tests;

public sealed class ToolTipThemeTests
{
    [Fact]
    public async Task ThemeRendersTextAndStructuredToolTipsOnADarkSurface()
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                VerifyToolTips();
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

    private static void VerifyToolTips()
    {
        var theme = new ResourceDictionary { Source = new Uri("/AudioMix;component/MixerTheme.xaml", UriKind.Relative) };
        var textTip = new ToolTip
        {
            Content = "Move left to favor Game or right to favor Chat. At 50/50 both gains are full.",
            Style = (Style)theme[typeof(ToolTip)]
        };
        textTip.Resources.MergedDictionaries.Add(theme);
        var border = Arrange(textTip);
        var text = Assert.IsType<TextBlock>(VisualTreeHelper.GetChild(border.Child, 0));
        Assert.Equal(textTip.Content, text.Text);
        Assert.Equal(TextWrapping.Wrap, text.TextWrapping);
        VerifyColors(theme, border, text);

        var heading = new TextBlock { Text = "Application details" };
        var panel = new StackPanel();
        panel.Children.Add(heading);
        panel.Children.Add(new TextBlock { Text = "2 sessions" });
        var detailsTip = new ToolTip { Content = panel, Style = textTip.Style };
        detailsTip.Resources.MergedDictionaries.Add(theme);
        border = Arrange(detailsTip);
        Assert.Same(panel, VisualTreeHelper.GetChild(border.Child, 0));
        VerifyColors(theme, border, heading);
    }

    private static Border Arrange(ToolTip tooltip)
    {
        tooltip.Measure(new Size(500, 300));
        tooltip.Arrange(new Rect(tooltip.DesiredSize));
        return Assert.IsType<Border>(VisualTreeHelper.GetChild(tooltip, 0));
    }

    private static void VerifyColors(ResourceDictionary theme, Border border, TextBlock text)
    {
        Assert.Equal(((SolidColorBrush)theme["Surface"]).Color, Assert.IsType<SolidColorBrush>(border.Background).Color);
        Assert.Equal(((SolidColorBrush)theme["Text"]).Color, Assert.IsType<SolidColorBrush>(text.Foreground).Color);
        Assert.True(text.ActualWidth > 0);
    }
}
