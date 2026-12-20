using System.Text.Json;
using AudioMix.Core;

namespace AudioMix.Application;

internal static class ClassificationRules
{
    public static async Task<Dictionary<string, ApplicationCategory>> ReadAsync(
        Stream stream, CancellationToken cancellationToken)
    {
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        if (document.RootElement.ValueKind != JsonValueKind.Object)
            throw new JsonException("Classification rules must be a JSON object.");

        var rules = new Dictionary<string, ApplicationCategory>(StringComparer.OrdinalIgnoreCase);
        foreach (var rule in document.RootElement.EnumerateObject())
        {
            if (!IsExecutableName(rule.Name))
                throw new JsonException($"Invalid executable name '{rule.Name}'.");
            if (rule.Value.ValueKind != JsonValueKind.String ||
                !TryParseCategory(rule.Value.GetString(), out var category))
                throw new JsonException($"Invalid classification category for '{rule.Name}'.");
            if (!rules.TryAdd(rule.Name, category))
                throw new JsonException($"Duplicate classification rule for '{rule.Name}'.");
        }
        return rules;
    }

    public static bool IsExecutableName(string name) =>
        name.Length > 4 && name == name.Trim() && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
        !name.Any(char.IsControl) && name.AsSpan().IndexOfAny("<>:\"/\\|?*") < 0;

    public static bool TryParseCategory(string? name, out ApplicationCategory category) =>
        Enum.TryParse(name, ignoreCase: true, out category) &&
        string.Equals(Enum.GetName(category), name, StringComparison.OrdinalIgnoreCase);
}
