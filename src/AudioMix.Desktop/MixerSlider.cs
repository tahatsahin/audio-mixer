using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace AudioMix.Desktop;

public sealed class MixerSlider : Slider
{
    private int wheelRemainder;
    private Track? SliderTrack => GetTemplateChild("PART_Track") as Track;

    public static readonly DependencyProperty ThumbHitWidthProperty = DependencyProperty.Register(
        nameof(ThumbHitWidth), typeof(double), typeof(MixerSlider), new PropertyMetadata(24d));

    public double ThumbHitWidth
    {
        get => (double)GetValue(ThumbHitWidthProperty);
        set => SetValue(ThumbHitWidthProperty, value);
    }

    public static readonly DependencyProperty ShowBalanceRailProperty = DependencyProperty.Register(
        nameof(ShowBalanceRail), typeof(bool), typeof(MixerSlider));

    public bool ShowBalanceRail
    {
        get => (bool)GetValue(ShowBalanceRailProperty);
        set => SetValue(ShowBalanceRailProperty, value);
    }

    public static readonly DependencyProperty ResetCommandProperty = DependencyProperty.Register(
        nameof(ResetCommand), typeof(ICommand), typeof(MixerSlider));

    public ICommand? ResetCommand
    {
        get => (ICommand?)GetValue(ResetCommandProperty);
        set => SetValue(ResetCommandProperty, value);
    }

    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2 && ResetCommand is { } reset && reset.CanExecute(null))
        {
            Focus();
            reset.Execute(null);
            e.Handled = true;
            return;
        }

        var startTrackDrag = IsMoveToPointEnabled && SliderTrack?.Thumb is { IsMouseOver: false };
        base.OnPreviewMouseLeftButtonDown(e);
        if (startTrackDrag && e.Handled)
        {
            Focus();
            CaptureMouse();
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!IsMouseCaptured || SliderTrack is not { Thumb: { } thumb } track)
            return;
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            ReleaseMouseCapture();
            return;
        }

        // Convert the absolute pointer position to a native drag delta. The arranged
        // thumb position can lag behind Value when multiple input events arrive together.
        var pointer = e.GetPosition(track);
        var vertical = Orientation == Orientation.Vertical;
        var unit = vertical ? track.ValueFromDistance(0, 1) : track.ValueFromDistance(1, 0);
        if (!double.IsFinite(unit) || unit == 0)
            return;

        var halfThumb = (vertical ? thumb.ActualHeight : thumb.ActualWidth) / 2;
        var extent = vertical ? track.ActualHeight : track.ActualWidth;
        var minimumPosition = unit > 0 ? halfThumb : extent - halfThumb;
        var valuePosition = minimumPosition + (Value - Minimum) / unit;
        var delta = (vertical ? pointer.Y : pointer.X) - valuePosition;
        OnThumbDragDelta(new DragDeltaEventArgs(vertical ? 0 : delta, vertical ? delta : 0) { Source = thumb });
        e.Handled = true;
    }

    protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonUp(e);
        if (IsMouseCaptured)
        {
            ReleaseMouseCapture();
            e.Handled = true;
        }
    }

    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
    {
        base.OnPreviewMouseWheel(e);
        if (e.Handled || !IsEnabled || !IsMouseOver || e.Delta == 0)
            return;

        e.Handled = true;
        if (IsMouseCaptureWithin)
            return;

        wheelRemainder += e.Delta;
        var steps = wheelRemainder / Mouse.MouseWheelDeltaForOneLine;
        wheelRemainder %= Mouse.MouseWheelDeltaForOneLine;
        var change = steps > 0 ? IncreaseSmall : DecreaseSmall;
        for (var step = 0; step < Math.Abs(steps); step++)
            change.Execute(null, this);
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        wheelRemainder = 0;
        base.OnMouseLeave(e);
    }
}
