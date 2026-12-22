using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using AudioMix.Application;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace AudioMix.Desktop;

public partial class QuickMixerWindow : Window
{
    private Drawing.Point anchor;
    private DispatcherOperation? layout;
    private bool placing;
    private bool closing;
    private bool dismissing;

    public QuickMixerWindow() => InitializeComponent();

    internal event Action? FullMixerRequested;
    internal event Action? SettingsRequested;
    internal event Action? ExitRequested;
    internal event Action? Dismissed;
    internal event Action<HotkeyAction>? TrayAudioActionRequested;
    internal Drawing.Point? RightPressAtDeactivation { get; private set; }

    internal void ShowNear(Drawing.Point pointer)
    {
        anchor = pointer;
        RightPressAtDeactivation = null;
        var monitor = Forms.Screen.FromPoint(pointer);
        var work = monitor.WorkingArea;
        Opacity = 0;
        placing = true;
        try
        {
            // Move the HWND onto the target monitor before measuring in that monitor's DIPs.
            var handle = new WindowInteropHelper(this).EnsureHandle();
            MoveWindow(handle, work.Left, work.Top);
            Show();
            Place();
            Opacity = 1;
            Activate();
        }
        finally { placing = false; }
        QueuePlacement();
    }

    protected override void OnDeactivated(EventArgs e)
    {
        base.OnDeactivated(e);
        if (placing || closing || dismissing || !IsVisible)
            return;

        if ((Forms.Control.MouseButtons & Forms.MouseButtons.Right) != 0)
            RightPressAtDeactivation = Forms.Cursor.Position;
        Dismiss();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Dismiss();
        }
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        QueuePlacement();
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        QueuePlacement();
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        closing = true;
        layout?.Abort();
        base.OnClosing(e);
    }

    internal void Dismiss()
    {
        if (closing || dismissing || !IsVisible)
            return;

        dismissing = true;
        try
        {
            layout?.Abort();
            Hide();
            OverflowToggle.IsChecked = false;
            DataContext = null;
        }
        finally { dismissing = false; }
        Dismissed?.Invoke();
    }

    private void QueuePlacement()
    {
        if (!IsVisible || closing || dismissing || placing || layout is { Status: DispatcherOperationStatus.Pending })
            return;
        layout = Dispatcher.InvokeAsync(Place, DispatcherPriority.Loaded);
    }

    private void Place()
    {
        var monitor = Forms.Screen.FromPoint(anchor);
        var work = monitor.WorkingArea;
        var dpi = VisualTreeHelper.GetDpi(this);
        var gap = Math.Max(1, (int)Math.Round(6 * dpi.DpiScaleX));
        MaxWidth = Math.Max(1, work.Width - gap * 2) / dpi.DpiScaleX;
        MaxHeight = Math.Max(1, work.Height - gap * 2) / dpi.DpiScaleY;
        UpdateLayout();
        var size = new Drawing.Size((int)Math.Ceiling(ActualWidth * dpi.DpiScaleX),
            (int)Math.Ceiling(ActualHeight * dpi.DpiScaleY));
        var position = GetPosition(monitor.Bounds, work, anchor, size, gap);
        MoveWindow(new WindowInteropHelper(this).Handle, position.X, position.Y);
    }

    internal static Drawing.Point GetPosition(Drawing.Rectangle screen, Drawing.Rectangle work,
        Drawing.Point pointer, Drawing.Size size, int gap)
    {
        // The tray click identifies the monitor. Prefer its reserved taskbar edge.
        // An auto-hidden taskbar may reserve no space, so use the nearest screen edge then.
        var edges = new[]
        {
            (Reserved: work.Top > screen.Top, Distance: Math.Abs(pointer.Y - screen.Top)),
            (Reserved: work.Bottom < screen.Bottom, Distance: Math.Abs(pointer.Y - screen.Bottom)),
            (Reserved: work.Left > screen.Left, Distance: Math.Abs(pointer.X - screen.Left)),
            (Reserved: work.Right < screen.Right, Distance: Math.Abs(pointer.X - screen.Right))
        };
        var edge = Enumerable.Range(0, edges.Length)
            .OrderByDescending(index => edges[index].Reserved)
            .ThenBy(index => edges[index].Distance)
            .First();
        var x = edge switch
        {
            2 => Math.Max(work.Left, pointer.X) + gap,
            3 => Math.Min(work.Right, pointer.X) - size.Width - gap,
            _ => pointer.X - size.Width / 2
        };
        var y = edge switch
        {
            0 => Math.Max(work.Top, pointer.Y) + gap,
            1 => Math.Min(work.Bottom, pointer.Y) - size.Height - gap,
            _ => pointer.Y - size.Height / 2
        };
        return new Drawing.Point(
            Math.Clamp(x, work.Left, Math.Max(work.Left, work.Right - size.Width)),
            Math.Clamp(y, work.Top, Math.Max(work.Top, work.Bottom - size.Height)));
    }

    private static void MoveWindow(IntPtr handle, int x, int y)
    {
        const uint noSize = 0x0001, noZOrder = 0x0004, noActivate = 0x0010;
        SetWindowPos(handle, IntPtr.Zero, x, y, 0, 0, noSize | noZOrder | noActivate);
    }

    private void OpenMixer(object sender, RoutedEventArgs e)
    {
        Dismiss();
        FullMixerRequested?.Invoke();
    }

    private void OpenSettings(object sender, RoutedEventArgs e)
    {
        Dismiss();
        SettingsRequested?.Invoke();
    }

    private void ExitMixer(object sender, RoutedEventArgs e)
    {
        Dismiss();
        ExitRequested?.Invoke();
    }

    private void RunTrayAudioAction(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: HotkeyAction action })
        {
            OverflowToggle.Focus();
            OverflowToggle.IsChecked = false;
            TrayAudioActionRequested?.Invoke(action);
        }
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr handle, IntPtr insertAfter, int x, int y,
        int width, int height, uint flags);
}
