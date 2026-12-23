using System.Security;
using Microsoft.Win32;

namespace AudioMix.Infrastructure.Windows;

public static class WindowsSteamInstallation
{
    public static IReadOnlyList<string> FindRoots()
    {
        var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        AddRegistryPaths(RegistryHive.CurrentUser, RegistryView.Default, roots);
        AddRegistryPaths(RegistryHive.LocalMachine, RegistryView.Registry32, roots);
        AddRegistryPaths(RegistryHive.LocalMachine, RegistryView.Registry64, roots);

        foreach (var location in new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles })
        {
            var folder = Environment.GetFolderPath(location);
            if (folder.Length != 0)
                roots.Add(Path.Combine(folder, "Steam"));
        }

        return roots.ToArray();
    }

    private static void AddRegistryPaths(RegistryHive hive, RegistryView view, HashSet<string> roots)
    {
        try
        {
            using var registry = RegistryKey.OpenBaseKey(hive, view);
            using var key = registry.OpenSubKey(@"Software\Valve\Steam");
            if (key?.GetValue("SteamPath") is string userPath)
                roots.Add(userPath);
            if (key?.GetValue("InstallPath") is string installPath)
                roots.Add(installPath);
        }
        catch (Exception ex) when (ex is IOException or SecurityException or UnauthorizedAccessException)
        {
            // Optional discovery sources may be missing or inaccessible.
        }
    }
}
