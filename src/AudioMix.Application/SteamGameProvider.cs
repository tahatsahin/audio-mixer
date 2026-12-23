using System.Globalization;
using AudioMix.Core;

namespace AudioMix.Application;

public sealed class SteamGameProvider(Func<IReadOnlyList<string>> findSteamRoots, TimeProvider? timeProvider = null)
    : IRefreshableCategoryProvider
{
    private static readonly TimeSpan CacheLifetime = TimeSpan.FromSeconds(30);
    private static readonly string[] AuxiliaryExecutableParts =
    [
        "launcher", "updater", "crashhandler", "crashreport", "crashpad", "redist",
        "easyanticheat", "battleye", "unins", "dedicatedserver", "backgroundservice", "prereqsetup",
        "gameoverlay", "steamwebhelper", "steamservice", "steamerrorreporter", "voicechat"
    ];
    private static readonly string[] NonGameDescriptions =
    [
        "steam client", "crash report", "crash handler", "game launcher", "dedicated server",
        "redistributable", "voice chat", "voice communication", "background service"
    ];
    private static readonly HashSet<string> AuxiliaryDirectories = new(StringComparer.OrdinalIgnoreCase)
    {
        "_CommonRedist", "redist", "redistributables", "installers", "prerequisites", "launcher",
        "crashreporter", "easyanticheat", "battleye"
    };
    private static readonly HashSet<string> AuxiliaryExecutables = new(StringComparer.OrdinalIgnoreCase)
    {
        "steam.exe", "steamservice.exe", "steamwebhelper.exe", "steamcmd.exe", "setup.exe",
        "install.exe", "dxsetup.exe", "update.exe", "service.exe", "launch.exe"
    };

    private readonly TimeProvider clock = timeProvider ?? TimeProvider.System;
    private readonly object cacheLock = new();
    private sealed record InstalledGame(string Path, uint AppId, string? Title);

    private IReadOnlyDictionary<string, InstalledGame> installed = new Dictionary<string, InstalledGame>();
    private Task? refresh;
    private long refreshedAt;

    public Task RefreshAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (cacheLock)
        {
            if (refresh is { IsCompletedSuccessfully: true } && clock.GetElapsedTime(refreshedAt) < CacheLifetime)
                return Task.CompletedTask;
            if (refresh is null || refresh.IsCompleted)
                refresh = Task.Run(() =>
                {
                    Volatile.Write(ref installed, Scan());
                    refreshedAt = clock.GetTimestamp();
                }, CancellationToken.None);
            return refresh.WaitAsync(cancellationToken);
        }
    }

    public ApplicationCategory? Classify(ApplicationMetadata identity) => Explain(identity)?.Category;

    public ClassificationDecision? Explain(ApplicationMetadata identity)
    {
        if (identity.Kind != ApplicationIdentityKind.Desktop ||
            NormalizeLocalPath(identity.ExecutablePath) is not { } path ||
            !Path.GetExtension(path).Equals(".exe", StringComparison.OrdinalIgnoreCase) ||
            ExecutableNames.Normalize(identity.ExecutableName) is not { } executable ||
            executable != ExecutableNames.Normalize(Path.GetFileName(path)) ||
            IsAuxiliaryExecutable(identity.ExecutableName) || IsAuxiliaryExecutable(identity.OriginalFilename) ||
            IsNonGameDescription(identity.ProductName) || IsNonGameDescription(identity.FileDescription))
            return null;

        var inventory = Volatile.Read(ref installed);
        for (var directory = Path.GetDirectoryName(path); directory is not null;
             directory = Path.GetDirectoryName(directory))
        {
            if (inventory.TryGetValue(directory, out var game))
                return new(ApplicationCategory.Game, "Executable is inside a verified Steam install directory",
                    "Steam", game.AppId.ToString(CultureInfo.InvariantCulture)) { DisplayName = game.Title };
            if (AuxiliaryDirectories.Contains(Path.GetFileName(directory)))
                break;
        }
        return null;
    }

    private Dictionary<string, InstalledGame> Scan()
    {
        var libraries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in findSteamRoots().Select(NormalizeLocalPath).OfType<string>().Where(IsLocalDrive))
        {
            libraries.Add(root);
            AddLibraries(Path.Combine(root, "steamapps", "libraryfolders.vdf"), libraries);
            AddLibraries(Path.Combine(root, "config", "libraryfolders.vdf"), libraries);
        }

        var games = new Dictionary<string, InstalledGame>(StringComparer.OrdinalIgnoreCase);
        var ambiguous = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var library in libraries)
        {
            var steamApps = Path.Combine(library, "steamapps");
            try
            {
                if (!Directory.Exists(steamApps))
                    continue;
                foreach (var manifest in Directory.EnumerateFiles(steamApps, "appmanifest_*.acf"))
                {
                    if (ReadGame(manifest, steamApps) is not { } game || ambiguous.Contains(game.Path))
                        continue;
                    if (games.TryGetValue(game.Path, out var previous) && previous.AppId != game.AppId)
                    {
                        games.Remove(game.Path);
                        ambiguous.Add(game.Path);
                    }
                    else
                        games[game.Path] = game;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A disconnected or unreadable Steam library does not affect the others.
            }
        }
        return games;
    }

    private static void AddLibraries(string index, HashSet<string> libraries)
    {
        if (ReadObject(index, "libraryfolders") is not { } entries)
            return;

        foreach (var (key, value) in entries)
        {
            if (!TryReadNumber(key, out _))
                continue;
            var path = value as string ?? (value as Dictionary<string, object>)?.GetValueOrDefault("path") as string;
            if (NormalizeLocalPath(path) is { } library && IsLocalDrive(library))
                libraries.Add(library);
        }
    }

    private static InstalledGame? ReadGame(string manifest, string steamApps)
    {
        if (ReadObject(manifest, "AppState") is not { } state ||
            !TryReadNumber(state.GetValueOrDefault("appid") as string, out var id) || id == 0 ||
            !Path.GetFileName(manifest).Equals($"appmanifest_{id.ToString(CultureInfo.InvariantCulture)}.acf",
                StringComparison.OrdinalIgnoreCase) ||
            !TryReadNumber(state.GetValueOrDefault("StateFlags") as string, out var flags) || (flags & 4) == 0 ||
            state.GetValueOrDefault("installdir") is not string directory || !IsSingleDirectoryName(directory) ||
            id is 228980 or 250820)
            return null;

        var title = (state.GetValueOrDefault("name") as string)?.Trim();
        if (IsNonGameDescription(title))
            return null;
        if (string.IsNullOrEmpty(title) || title.Any(char.IsControl))
            title = null;
        var path = NormalizeLocalPath(Path.Combine(steamApps, "common", directory));
        return path is not null && Directory.Exists(path) ? new(path, id, title) : null;
    }

    private static Dictionary<string, object>? ReadObject(string path, string key)
    {
        try { return SteamKeyValues.Read(path).GetValueOrDefault(key) as Dictionary<string, object>; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException) { return null; }
    }

    private static bool TryReadNumber(string? value, out uint number) =>
        uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out number);

    private static bool IsSingleDirectoryName(string name) =>
        name.Length != 0 && !name.Any(char.IsControl) && !name.EndsWith('.') && !name.EndsWith(' ') &&
        name.AsSpan().IndexOfAny("<>:\"/\\|?*") < 0;

    private static bool IsAuxiliaryExecutable(string? name)
    {
        if (name is null)
            return false;
        var filename = ExecutableNames.FileName(name);
        var stem = string.Concat(Path.GetFileNameWithoutExtension(filename).Where(char.IsLetterOrDigit));
        return AuxiliaryExecutables.Contains(filename) ||
            stem.EndsWith("service", StringComparison.OrdinalIgnoreCase) ||
            AuxiliaryExecutableParts.Any(part => stem.Contains(part, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsNonGameDescription(string? value) =>
        value is not null && NonGameDescriptions.Any(part => value.Contains(part, StringComparison.OrdinalIgnoreCase));

    private static string? NormalizeLocalPath(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        var path = value.Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar);
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(new string(Path.DirectorySeparatorChar, 2), StringComparison.Ordinal))
            return null;
        try { return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)); }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException) { return null; }
    }

    private static bool IsLocalDrive(string path) =>
        !OperatingSystem.IsWindows() || new DriveInfo(path).DriveType != DriveType.Network;
}
