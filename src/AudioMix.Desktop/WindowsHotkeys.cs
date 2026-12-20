using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using AudioMix.Application;

namespace AudioMix.Desktop;

internal sealed class WindowsHotkeys : IDisposable
{
    private const int HotkeyMessage = 0x0312;
    private const uint NoRepeat = 0x4000;
    private const int RegistrationBase = 100;
    private const int AlreadyRegistered = 1409;

    private readonly HwndSource window;
    private readonly HotkeyRegistrations registrations;
    private readonly Action<HotkeyAction> execute;
    private bool disposed;

    public WindowsHotkeys(Action<HotkeyAction> execute)
    {
        this.execute = execute;
        window = new HwndSource(new HwndSourceParameters("AudioMix shortcuts")
        {
            ParentWindow = new IntPtr(-3) // HWND_MESSAGE
        });
        registrations = new HotkeyRegistrations(Register, Unregister);
        window.AddHook(Receive);
    }

    public IReadOnlyList<string> Apply(HotkeyPreferences preferences) => registrations.Apply(preferences);

    private string? Register(HotkeyAction action, HotkeyChord chord)
    {
        if (RegisterHotKey(window.Handle, RegistrationBase + (int)action, (uint)chord.Modifiers | NoRepeat, chord.VirtualKey))
            return null;
        var error = Marshal.GetLastWin32Error();
        return error == AlreadyRegistered ? "Already in use by Windows or another application." : new Win32Exception(error).Message;
    }

    private void Unregister(HotkeyAction action) =>
        UnregisterHotKey(window.Handle, RegistrationBase + (int)action);

    private IntPtr Receive(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message != HotkeyMessage)
            return IntPtr.Zero;
        var action = (HotkeyAction)(wParam.ToInt32() - RegistrationBase);
        var packed = unchecked((uint)lParam.ToInt64());
        var chord = new HotkeyChord((HotkeyModifiers)(packed & 0x7), packed >> 16);
        if (registrations.Matches(action, chord))
        {
            handled = true;
            _ = window.Dispatcher.InvokeAsync(() =>
            {
                if (!disposed && registrations.Matches(action, chord))
                    execute(action);
            });
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        registrations.Dispose();
        window.RemoveHook(Receive);
        window.Dispose();
    }

    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);

    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr hwnd, int id);
}
