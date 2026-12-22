using System.Text.Json;
using AudioMix.Core;

namespace AudioMix.Application;

public static class ApplicationIdentityResolver
{
    private static readonly Lazy<Dictionary<string, string>> FriendlyNames = new(LoadFriendlyNames);

    public static ApplicationMetadata Resolve(uint processId, string? processName = null,
        string? executablePath = null, string? productName = null, string? fileDescription = null,
        string? originalFilename = null, string? applicationUserModelId = null, string? packageFamilyName = null,
        bool isSystemSounds = false, bool inaccessible = false)
    {
        if (isSystemSounds)
            return new(processId, null, null, null, null, null, null, null, null,
                "System Sounds", "SYSTEM-SOUNDS", ApplicationIdentityKind.SystemSounds);

        var executableName = executablePath is null ? null : ExecutableNames.FileName(executablePath);
        var key = ExecutableNames.Normalize(executableName ?? processName);
        if (executableName is null && key is not null)
        {
            var name = processName!.Trim();
            executableName = name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name : name + ".exe";
        }
        processName ??= executableName?.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) == true
            ? executableName[..^4] : executableName;

        var mapped = key is not null ? FriendlyNames.Value.GetValueOrDefault(key) : null;
        var displayName = mapped ?? Clean(fileDescription) ?? Clean(productName) ?? Clean(processName) ??
            (inaccessible ? "Inaccessible application" : "Unknown application");

        var stableId = applicationUserModelId is not null ? "APP:" + applicationUserModelId.ToUpperInvariant()
            : packageFamilyName is not null && key is not null ? $"PACKAGE:{packageFamilyName.ToUpperInvariant()}|{key}"
            : executablePath is not null ? "PATH:" + StableDesktopPath(executablePath).ToUpperInvariant()
            : key is not null ? "EXE:" + key : null;

        var kind = inaccessible ? ApplicationIdentityKind.Inaccessible
            : applicationUserModelId is not null || packageFamilyName is not null ? ApplicationIdentityKind.Packaged
            : key is not null ? ApplicationIdentityKind.Desktop : ApplicationIdentityKind.Unknown;
        return new(processId, processName, executableName, executablePath, Clean(productName),
            Clean(fileDescription), Clean(originalFilename), applicationUserModelId, packageFamilyName,
            displayName, stableId, kind);
    }

    internal static string StableDesktopPath(string path)
    {
        var executable = ExecutableNames.FileName(path);
        var key = ExecutableNames.Normalize(executable);
        if (key is null || !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            return path;

        var directory = path[..^(executable.Length + (path.Length > executable.Length ? 1 : 0))];
        var versionDirectory = ExecutableNames.FileName(directory);
        if (directory.Length <= versionDirectory.Length ||
            !versionDirectory.StartsWith("app-", StringComparison.OrdinalIgnoreCase) ||
            !Version.TryParse(versionDirectory[4..], out _))
            return path;

        var root = directory[..^(versionDirectory.Length + 1)];
        return string.Equals(ExecutableNames.Normalize(ExecutableNames.FileName(root)), key, StringComparison.Ordinal)
            ? root + "\\" + executable : path;
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static Dictionary<string, string> LoadFriendlyNames()
    {
        using var stream = typeof(ApplicationIdentityResolver).Assembly
            .GetManifestResourceStream("AudioMix.Application.ApplicationNames.json")
            ?? throw new InvalidOperationException("The built-in application names are missing.");
        var names = JsonSerializer.Deserialize<Dictionary<string, string>>(stream)
            ?? throw new JsonException("Application names are missing.");
        return names.ToDictionary(pair => ExecutableNames.Normalize(pair.Key) ??
            throw new JsonException($"Invalid application name key '{pair.Key}'."), pair => pair.Value);
    }
}
