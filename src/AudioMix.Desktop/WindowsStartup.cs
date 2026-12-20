using System.IO;
using Microsoft.Win32;

namespace AudioMix.Desktop;

internal static class WindowsStartup
{
    public static void SetEnabled(bool enabled)
    {
        using var run = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")
            ?? throw new InvalidOperationException("The Windows startup key is unavailable.");
        if (!enabled)
        {
            run.DeleteValue("AudioMix", throwOnMissingValue: false);
            return;
        }

        var executable = Environment.ProcessPath ?? throw new InvalidOperationException("AudioMix executable was not found.");
        var command = Path.GetFileNameWithoutExtension(executable).Equals("dotnet", StringComparison.OrdinalIgnoreCase)
            ? $"\"{executable}\" \"{typeof(App).Assembly.Location}\"" : $"\"{executable}\"";
        if (command.Length > 260)
            throw new InvalidOperationException("The AudioMix startup command is too long for Windows.");
        run.SetValue("AudioMix", command, RegistryValueKind.String);
    }
}
