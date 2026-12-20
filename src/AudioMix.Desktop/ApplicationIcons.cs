using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AudioMix.Desktop;

internal sealed class ApplicationIcons
{
    private readonly ConcurrentDictionary<string, ImageSource> icons = new(StringComparer.OrdinalIgnoreCase);

    public Task<ImageSource?> GetAsync(string executable, uint processId) =>
        icons.TryGetValue(executable, out var cached)
            ? Task.FromResult<ImageSource?>(cached)
            : Task.Run(() => Load(executable, processId));

    private ImageSource? Load(string executable, uint processId)
    {
        if (processId == 0 || processId > int.MaxValue)
            return null;

        try
        {
            using var process = Process.GetProcessById((int)processId);
            var module = process.MainModule;
            if (module is null || !string.Equals(module.ModuleName, executable, StringComparison.OrdinalIgnoreCase))
                return null;

            const uint iconFlags = 0x100;
            if (SHGetFileInfo(module.FileName, 0, out var info,
                    (uint)Marshal.SizeOf<ShellFileInfo>(), iconFlags) == IntPtr.Zero || info.Icon == IntPtr.Zero)
                return null;

            try
            {
                var image = Imaging.CreateBitmapSourceFromHIcon(info.Icon, Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions());
                image.Freeze();
                return icons.GetOrAdd(executable, image);
            }
            finally
            {
                DestroyIcon(info.Icon);
            }
        }
        catch (Exception ex) when (ex is Win32Exception or ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShellFileInfo
    {
        public IntPtr Icon;
        public int IconIndex;
        public uint Attributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string DisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string TypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(string path, uint attributes, out ShellFileInfo info,
        uint size, uint flags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr icon);
}
