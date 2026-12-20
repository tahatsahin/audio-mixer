using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AudioMix.Core;

namespace AudioMix.Desktop;

internal sealed class ApplicationIcons
{
    private const int CacheCapacity = 128;
    private const uint IconFlag = 0x100;
    private const uint PidlFlag = 0x8;
    private const int ChangedApartment = unchecked((int)0x80010106);

    private readonly Dictionary<string, Task<ImageSource?>> cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim extractionSlots = new(2);

    public static string? GetSourceKey(ApplicationMetadata identity) =>
        identity.ApplicationUserModelId is null && identity.ExecutablePath is null
            ? null : $"{identity.ApplicationUserModelId}|{identity.ExecutablePath}";

    public Task<ImageSource?> GetAsync(ApplicationMetadata identity)
    {
        var key = GetSourceKey(identity);
        if (key is null)
            return Task.FromResult<ImageSource?>(null);

        lock (cache)
        {
            if (cache.TryGetValue(key, out var existing))
                return existing;

            if (cache.Count == CacheCapacity)
            {
                var completed = cache.FirstOrDefault(entry => entry.Value.IsCompleted).Key;
                if (completed is null)
                    return Task.FromResult<ImageSource?>(null);
                cache.Remove(completed);
            }

            var extraction = ExtractAsync(identity);
            cache.Add(key, extraction);
            return extraction;
        }
    }

    private async Task<ImageSource?> ExtractAsync(ApplicationMetadata identity)
    {
        await extractionSlots.WaitAsync().ConfigureAwait(false);
        try { return await Task.Run(() => Extract(identity)).ConfigureAwait(false); }
        finally { extractionSlots.Release(); }
    }

    private static ImageSource? Extract(ApplicationMetadata identity)
    {
        var initialized = CoInitializeEx(IntPtr.Zero, 0);
        if (initialized < 0 && initialized != ChangedApartment)
            return null;

        try
        {
            if (identity.ApplicationUserModelId is { } appId &&
                SHParseDisplayName("shell:AppsFolder\\" + appId, IntPtr.Zero, out var item, 0, out _) >= 0 &&
                item != IntPtr.Zero)
            {
                try
                {
                    if (SHGetFileInfoForItem(item, 0, out var info, InfoSize, IconFlag | PidlFlag) != IntPtr.Zero)
                    {
                        var image = CopyIcon(info.Icon);
                        if (image is not null)
                            return image;
                    }
                    else if (info.Icon != IntPtr.Zero)
                        DestroyIcon(info.Icon);
                }
                finally { Marshal.FreeCoTaskMem(item); }
            }

            if (identity.ExecutablePath is not { } path)
                return null;

            if (SHGetFileInfoW(path, 0, out var file, InfoSize, IconFlag) != IntPtr.Zero)
                return CopyIcon(file.Icon);

            if (file.Icon != IntPtr.Zero)
                DestroyIcon(file.Icon);
            return null;
        }
        catch (Exception ex) when (ex is COMException or ArgumentException or InvalidOperationException)
        {
            return null;
        }
        finally
        {
            if (initialized >= 0)
                CoUninitialize();
        }
    }

    private static ImageSource? CopyIcon(IntPtr icon)
    {
        if (icon == IntPtr.Zero)
            return null;

        try
        {
            var image = Imaging.CreateBitmapSourceFromHIcon(icon, Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            return image;
        }
        finally { DestroyIcon(icon); }
    }

    private static uint InfoSize { get; } = (uint)Marshal.SizeOf<ShellFileInfo>();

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

    [DllImport("ole32.dll", ExactSpelling = true)]
    private static extern int CoInitializeEx(IntPtr reserved, uint flags);

    [DllImport("ole32.dll", ExactSpelling = true)]
    private static extern void CoUninitialize();

    [DllImport("shell32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int SHParseDisplayName(string name, IntPtr bindContext, out IntPtr item,
        uint attributes, out uint attributesFound);

    [DllImport("shell32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfoW(string path, uint attributes, out ShellFileInfo info,
        uint size, uint flags);

    [DllImport("shell32.dll", EntryPoint = "SHGetFileInfoW", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfoForItem(IntPtr item, uint attributes, out ShellFileInfo info,
        uint size, uint flags);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr icon);
}
