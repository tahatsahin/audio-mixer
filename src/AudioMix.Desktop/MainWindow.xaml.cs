using System.Windows;

using System.Windows.Controls;
using System.Windows.Input;

namespace AudioMix.Desktop;

public partial class MainWindow : Window
{
    private const string ApplicationDragFormat = "AudioMix.ApplicationStrip";
    private Point dragOrigin;
    private ApplicationStrip? dragSource;
    private ApplicationStrip? dragging;

    public MainWindow() => InitializeComponent();

    private void OpenApplicationMenu(object sender, RoutedEventArgs e)
    {
        if (sender is Button { ContextMenu: { } menu } button)
        {
            menu.PlacementTarget = button;
            menu.IsOpen = true;
        }
    }

    internal event Action? SettingsRequested;

    private void OpenSettings(object sender, RoutedEventArgs e) => SettingsRequested?.Invoke();

    private void AppDragStart(object sender, MouseButtonEventArgs e)
    {
        dragSource = (sender as FrameworkElement)?.DataContext as ApplicationStrip;
        dragOrigin = e.GetPosition(this);
    }

    private void AppDragMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            dragSource = null;
            return;
        }

        if (dragSource is not { CanMove: true } row ||
            sender is not FrameworkElement element || !ReferenceEquals(row, element.DataContext))
            return;

        var current = e.GetPosition(this);
        if (Math.Abs(current.X - dragOrigin.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(current.Y - dragOrigin.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;

        dragSource = null;
        dragging = row;
        try { DragDrop.DoDragDrop(element, new DataObject(ApplicationDragFormat, "Move"), DragDropEffects.Move); }
        finally { dragging = null; }
    }

    private ApplicationStrip? GetDropSource(object sender, DragEventArgs e, out CategoryStrip? target)
    {
        target = (sender as FrameworkElement)?.DataContext as CategoryStrip;
        return target is not null && dragging is { CanMove: true } row &&
            row.Category != target.Category && e.Data.GetDataPresent(ApplicationDragFormat, autoConvert: false)
            ? row : null;
    }

    private void CategoryDragOver(object sender, DragEventArgs e)
    {
        e.Effects = GetDropSource(sender, e, out _) is null ? DragDropEffects.None : DragDropEffects.Move;
        e.Handled = true;
    }

    private void CategoryDrop(object sender, DragEventArgs e)
    {
        var row = GetDropSource(sender, e, out var target);
        if (row is not null && target is not null)
            row.MoveToCategoryCommand.Execute(target.Category);
        e.Handled = true;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        const int useImmersiveDarkMode = 20;
        var enabled = 1;
        DwmSetWindowAttribute(new System.Windows.Interop.WindowInteropHelper(this).Handle,
            useImmersiveDarkMode, in enabled, sizeof(int));
    }

    [System.Runtime.InteropServices.DllImport("dwmapi.dll", ExactSpelling = true)]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, in int value, int size);
}
