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
        var normalizedNames = new HashSet<string>();
        foreach (var rule in document.RootElement.EnumerateObject())
        {
            var normalized = ExecutableNames.Normalize(rule.Name);
            if (normalized is null)
                throw new JsonException($"Invalid executable name '{rule.Name}'.");
            if (rule.Value.ValueKind != JsonValueKind.String ||
                !TryParseCategory(rule.Value.GetString(), out var category))
                throw new JsonException($"Invalid classification category for '{rule.Name}'.");
            if (!normalizedNames.Add(normalized))
                throw new JsonException($"Duplicate classification rule for '{rule.Name}'.");
            rules.Add(rule.Name, category);
        }
        return rules;
    }

    public static bool TryParseCategory(string? name, out ApplicationCategory category) =>
        Enum.TryParse(name, ignoreCase: true, out category) &&
        string.Equals(Enum.GetName(category), name, StringComparison.OrdinalIgnoreCase);
}
