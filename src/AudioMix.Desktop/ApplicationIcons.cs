using System.Runtime.InteropServices;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AudioMix.Core;

namespace AudioMix.Desktop;

internal sealed class ApplicationIcons(Action<string> log)
{
    private const int CacheCapacity = 128;
    private const uint IconFlag = 0x100;
    private const uint PidlFlag = 0x8;
    private const int ChangedApartment = unchecked((int)0x80010106);

    private readonly Dictionary<string, (Task<ImageSource?> Task, long Started)> cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ImageSource> lastGood = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim extractionSlots = new(2);

    public static string GetSourceKey(ApplicationMetadata identity) =>
        $"{identity.StableId}|{identity.ApplicationUserModelId}|{identity.MainExecutablePath}|{identity.ExecutablePath}|{identity.SessionIconPath}";

    public Task<ImageSource?> GetAsync(ApplicationMetadata identity)
    {
        var key = GetSourceKey(identity);
        if (identity.Kind == ApplicationIdentityKind.SystemSounds)
            return Task.FromResult<ImageSource?>(null);

        lock (cache)
        {
            if (cache.TryGetValue(key, out var existing))
            {
                if (!existing.Task.IsCompletedSuccessfully || existing.Task.Result is not null ||
                    Environment.TickCount64 - existing.Started < 30_000)
                    return existing.Task;
                cache.Remove(key);
            }

            if (cache.Count == CacheCapacity)
            {
                var completed = cache.FirstOrDefault(entry => entry.Value.Task.IsCompleted).Key;
                if (completed is null)
                    return Task.FromResult<ImageSource?>(null);
                cache.Remove(completed);
            }

            var extraction = ExtractAsync(identity);
            cache.Add(key, (extraction, Environment.TickCount64));
            return extraction;
        }
    }

    private async Task<ImageSource?> ExtractAsync(ApplicationMetadata identity)
    {
        await extractionSlots.WaitAsync().ConfigureAwait(false);
        try
        {
            var image = await Task.Run(() => Extract(identity)).ConfigureAwait(false);
            if (image is null)
                log($"Icon lookup failed for {identity.DisplayName} ({identity.ExecutablePath ?? "image path unavailable"}). " +
                    $"Owner={identity.MainExecutablePath ?? "none"}; package={identity.ApplicationUserModelId ?? "none"}; " +
                    $"session icon={identity.SessionIconPath ?? "none"}.");
            lock (cache)
            {
                if (identity.StableId is not { } id)
                    return image;
                if (image is null)
                    return lastGood.GetValueOrDefault(id);
                if (lastGood.Count >= CacheCapacity && !lastGood.ContainsKey(id))
                    lastGood.Remove(lastGood.Keys.First());
                lastGood[id] = image;
                return image;
            }
        }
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

            var main = identity.MainExecutablePath ?? identity.ExecutablePath;
            return ReadResource(main)
                ?? ReadShortcut(identity.DisplayName, main)
                ?? ReadResource(identity.SessionIconPath)
                ?? (identity.MainExecutablePath is null ? null : ReadResource(identity.ExecutablePath));
        }
        catch (Exception ex) when (ex is COMException or ArgumentException or InvalidOperationException or
            IOException or UnauthorizedAccessException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        {
            return null;
        }
        finally
        {
            if (initialized >= 0)
                CoUninitialize();
        }
    }

    private static ImageSource? ReadResource(string? location)
    {
        if (string.IsNullOrWhiteSpace(location))
            return null;
        var path = Environment.ExpandEnvironmentVariables(location.Trim());
        var index = 0;
        var comma = path.LastIndexOf(',');
        if (comma >= 0 && int.TryParse(path.AsSpan(comma + 1), out var resourceIndex))
        {
            path = path[..comma];
            index = resourceIndex;
        }
        path = path.Trim().Trim('"');
        if (path.Length < 3 || !char.IsAsciiLetter(path[0]) || path[1] != ':' || path[2] != '\\' ||
            !File.Exists(path))
            return null;
        ExtractIconExW(path, index, out var icon, IntPtr.Zero, 1);
        return CopyIcon(icon);
    }

    private static ImageSource? ReadShortcut(string displayName, string? executable)
    {
        if (executable is null)
            return null;
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            displayName + ".lnk",
            Path.GetFileNameWithoutExtension(executable) + ".lnk"
        };
        var roots = new[] { Environment.SpecialFolder.Programs, Environment.SpecialFolder.CommonPrograms,
            Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.CommonDesktopDirectory };
        var shellType = Type.GetTypeFromProgID("WScript.Shell");
        if (shellType is null)
            return null;
        var shell = Activator.CreateInstance(shellType);
        if (shell is null)
            return null;
        try
        {
            foreach (var root in roots.Select(Environment.GetFolderPath).Where(Directory.Exists))
            {
                var options = new EnumerationOptions
                {
                    IgnoreInaccessible = true,
                    RecurseSubdirectories = true,
                    MaxRecursionDepth = 3,
                    AttributesToSkip = FileAttributes.ReparsePoint
                };
                foreach (var link in Directory.EnumerateFiles(root, "*.lnk", options).Take(512))
                {
                    if (!names.Contains(Path.GetFileName(link)))
                        continue;
                    object shortcut = ((dynamic)shell).CreateShortcut(link);
                    try
                    {
                        if (string.Equals((string)((dynamic)shortcut).TargetPath, executable, StringComparison.OrdinalIgnoreCase) &&
                            ReadResource((string)((dynamic)shortcut).IconLocation) is { } icon)
                            return icon;
                    }
                    catch (Exception ex) when (ex is COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { }
                    finally { Marshal.ReleaseComObject(shortcut); }
                }
            }
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or COMException)
        {
            return null;
        }
        finally { Marshal.ReleaseComObject(shell); }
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
    private static extern uint ExtractIconExW(string path, int index, out IntPtr largeIcon,
        IntPtr smallIcon, uint count);

    [DllImport("shell32.dll", EntryPoint = "SHGetFileInfoW", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfoForItem(IntPtr item, uint attributes, out ShellFileInfo info,
        uint size, uint flags);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr icon);
}
