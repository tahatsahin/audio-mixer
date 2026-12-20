using System.Text.Json;
using System.Text.Json.Serialization;
using AudioMix.Core;

namespace AudioMix.Application;

// This adapter uses only portable file and JSON APIs. The host chooses the preferences path.
public sealed class JsonClassificationPreferences(string path) : IClassificationPreferences
{
    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter<ApplicationCategory>(allowIntegerValues: false) }
    };

    private readonly string path = Path.GetFullPath(path);

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AudioMix", "classification-overrides.json");

    public async Task<IReadOnlyDictionary<string, ApplicationCategory>> LoadAsync(
        CancellationToken cancellationToken = default) =>
        await LoadRulesAsync(cancellationToken).ConfigureAwait(false);

    public async Task SetOverrideAsync(string executableName, ApplicationCategory? category,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(executableName);
        var normalized = ExecutableNames.Normalize(executableName)
            ?? throw new ArgumentException("Use an executable filename with or without .exe.", nameof(executableName));
        if (category is { } value && !Enum.IsDefined(value))
            throw new ArgumentOutOfRangeException(nameof(category));

        cancellationToken.ThrowIfCancellationRequested();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        // A separate lock keeps the read-modify-write operation exclusive across hosts.
        using var writeLock = new FileStream(path + ".lock", FileMode.OpenOrCreate,
            FileAccess.ReadWrite, FileShare.None);
        var rules = await LoadRulesAsync(cancellationToken).ConfigureAwait(false);
        var existingKey = rules.Keys.FirstOrDefault(name => ExecutableNames.Normalize(name) == normalized);
        if (category is { } selected)
            rules[existingKey ?? normalized.ToLowerInvariant()] = selected;
        else if (existingKey is null || !rules.Remove(existingKey))
            return;

        await AtomicJson.WriteAsync(path, rules, WriteOptions, cancellationToken).ConfigureAwait(false);
    }

    public async Task ResetAllAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var writeLock = new FileStream(path + ".lock", FileMode.OpenOrCreate,
            FileAccess.ReadWrite, FileShare.None);
        // Keep invalid user data intact rather than silently replacing it.
        await LoadRulesAsync(cancellationToken).ConfigureAwait(false);
        await AtomicJson.WriteAsync(path, new Dictionary<string, ApplicationCategory>(),
            WriteOptions, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Dictionary<string, ApplicationCategory>> LoadRulesAsync(
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        FileStream stream;
        try
        {
            stream = new FileStream(path, FileMode.Open, FileAccess.Read,
                FileShare.Read | FileShare.Delete, bufferSize: 4096, useAsync: true);
        }
        catch (IOException ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return new Dictionary<string, ApplicationCategory>(StringComparer.OrdinalIgnoreCase);
        }

        await using (stream)
            return await ClassificationRules.ReadAsync(stream, cancellationToken).ConfigureAwait(false);
    }
}
