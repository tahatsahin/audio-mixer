using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using AudioMix.Application;
using AudioMix.Core;
using Microsoft.Win32.SafeHandles;

namespace AudioMix.Infrastructure.Windows;

internal static class WindowsApplicationIdentity
{
    private const uint QueryLimitedInformation = 0x1000;
    private const int AccessDenied = 5;
    private const int InsufficientBuffer = 122;
    private static readonly Dictionary<string, (FileVersionInfo? Metadata, long ReadAt)> Versions =
        new(StringComparer.OrdinalIgnoreCase);

    public static ApplicationMetadata Resolve(uint pid, bool isSystemSounds)
    {
        if (isSystemSounds || pid == 0 || pid > int.MaxValue)
            return ApplicationIdentityResolver.Resolve(pid, isSystemSounds: isSystemSounds);

        using var process = OpenProcess(QueryLimitedInformation, false, pid);
        if (process.IsInvalid)
        {
            var denied = Marshal.GetLastWin32Error() == AccessDenied;
            return ApplicationIdentityResolver.Resolve(pid, processName: ReadProcessName(pid), inaccessible: denied);
        }

        var path = ReadImagePath(process, out var pathDenied);
        var appId = ReadPackageValue(process, GetApplicationUserModelId);
        var family = ReadPackageValue(process, GetPackageFamilyName);
        if (path is null)
            return ApplicationIdentityResolver.Resolve(pid, processName: ReadProcessName(pid),
                applicationUserModelId: appId, packageFamilyName: family, inaccessible: pathDenied);

        var version = ReadVersion(path);

        return ApplicationIdentityResolver.Resolve(pid, executablePath: path, productName: version?.ProductName,
            fileDescription: version?.FileDescription, originalFilename: version?.OriginalFilename,
            applicationUserModelId: appId, packageFamilyName: family) with
        {
            MainExecutablePath = FindSteamOwner(path, version)
        };
    }

    private static FileVersionInfo? ReadVersion(string path)
    {
        lock (Versions)
        {
            var now = Environment.TickCount64;
            if (Versions.TryGetValue(path, out var cached) && now - cached.ReadAt < 60_000)
                return cached.Metadata;
            FileVersionInfo? version = null;
            try { version = FileVersionInfo.GetVersionInfo(path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception) { }
            if (Versions.Count >= 256 && !Versions.ContainsKey(path))
                Versions.Remove(Versions.MinBy(entry => entry.Value.ReadAt).Key);
            Versions[path] = (version, now);
            return version;
        }
    }

    private static string? FindSteamOwner(string path, FileVersionInfo? version)
    {
        if (!string.Equals(version?.OriginalFilename, "steamwebhelper.exe", StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(version?.CompanyName, "Valve Corporation", StringComparison.OrdinalIgnoreCase))
            return null;

        foreach (var suffix in new[] { @"\bin\cef\cef.win64\steamwebhelper.exe", @"\bin\cef\cef.win7x64\steamwebhelper.exe" })
        {
            if (!path.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                continue;
            var candidate = path[..^suffix.Length] + @"\steam.exe";
            var owner = ReadVersion(candidate);
            if (string.Equals(owner?.OriginalFilename, "steam.exe", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(owner?.CompanyName, version!.CompanyName, StringComparison.OrdinalIgnoreCase))
                return candidate;
        }
        return null;
    }

    private static string? ReadImagePath(SafeProcessHandle process, out bool accessDenied)
    {
        var buffer = new StringBuilder(512);
        uint size = (uint)buffer.Capacity;
        if (QueryFullProcessImageNameW(process, 0, buffer, ref size))
        {
            accessDenied = false;
            return buffer.ToString();
        }

        var error = Marshal.GetLastWin32Error();
        if (error == InsufficientBuffer)
        {
            buffer.EnsureCapacity(32768);
            size = (uint)buffer.Capacity;
            if (QueryFullProcessImageNameW(process, 0, buffer, ref size))
            {
                accessDenied = false;
                return buffer.ToString();
            }
            error = Marshal.GetLastWin32Error();
        }

        accessDenied = error == AccessDenied;
        return null;
    }

    private delegate int PackageQuery(SafeProcessHandle process, ref uint length, StringBuilder? value);

    private static string? ReadPackageValue(SafeProcessHandle process, PackageQuery query)
    {
        uint length = 0;
        if (query(process, ref length, null) != InsufficientBuffer || length == 0 || length > 32768)
            return null;

        var buffer = new StringBuilder((int)length);
        return query(process, ref length, buffer) == 0 && buffer.Length > 0 ? buffer.ToString() : null;
    }

    private static string? ReadProcessName(uint pid)
    {
        try
        {
            using var process = Process.GetProcessById((int)pid);
            return process.ProcessName;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception)
        {
            return null;
        }
    }

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint desiredAccess,
        [MarshalAs(UnmanagedType.Bool)] bool inheritHandle, uint processId);

    [DllImport("kernel32.dll", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryFullProcessImageNameW(SafeProcessHandle process, uint flags,
        StringBuilder executable, ref uint size);

    [DllImport("kernel32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int GetApplicationUserModelId(SafeProcessHandle process, ref uint length,
        StringBuilder? value);

    [DllImport("kernel32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int GetPackageFamilyName(SafeProcessHandle process, ref uint length,
        StringBuilder? value);
}
