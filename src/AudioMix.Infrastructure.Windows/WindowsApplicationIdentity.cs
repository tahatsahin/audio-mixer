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

        FileVersionInfo? version = null;
        try { version = FileVersionInfo.GetVersionInfo(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception)
        {
            // The executable path remains useful if the file disappears or metadata is protected.
        }

        return ApplicationIdentityResolver.Resolve(pid, executablePath: path, productName: version?.ProductName,
            fileDescription: version?.FileDescription, originalFilename: version?.OriginalFilename,
            applicationUserModelId: appId, packageFamilyName: family);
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
