namespace AudioMix.Core;

public static class ExecutableNames
{
    // Configuration keys describe a filename, never a path.
    public static string? Normalize(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return null;

        var value = name.Trim();
        if (value.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            value = value[..^4];

        if (value.Length == 0 || value is "." or ".." || value.EndsWith('.') ||
            value.Any(char.IsControl) || value.AsSpan().IndexOfAny("<>:\"/\\|?*") >= 0)
            return null;

        return value.ToUpperInvariant() + ".EXE";
    }

    public static string FileName(string path) => path[(path.LastIndexOfAny(['\\', '/']) + 1)..];
}

public enum ApplicationIdentityKind { Desktop, Packaged, SystemSounds, Inaccessible, Unknown }

public sealed record ApplicationMetadata(
    uint ProcessId,
    string? ProcessName,
    string? ExecutableName,
    string? ExecutablePath,
    string? ProductName,
    string? FileDescription,
    string? OriginalFilename,
    string? ApplicationUserModelId,
    string? PackageFamilyName,
    string DisplayName,
    string? StableId,
    ApplicationIdentityKind Kind)
{
    public string? MainExecutablePath { get; init; }
    public string? SessionIconPath { get; init; }
}
