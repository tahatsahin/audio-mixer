namespace AudioMix.Core;

public enum ApplicationCategory
{
    Game,
    Chat,
    Media,
    System,
    Other
}

public interface IApplicationCategoryProvider
{
    ApplicationCategory? Classify(ApplicationMetadata identity);

    ClassificationDecision? Explain(ApplicationMetadata identity) =>
        Classify(identity) is { } category ? new(category, "Application metadata", GetType().Name) : null;
}

public readonly record struct ClassificationDecision(
    ApplicationCategory Category, string Reason, string? Provider = null, string? ProviderApplicationId = null)
{
    public string? DisplayName { get; init; }
}

public sealed class ApplicationClassifier
{
    private readonly Dictionary<string, ApplicationCategory> builtInRules;
    private readonly Dictionary<string, ApplicationCategory> overrides;
    private readonly IReadOnlyList<IApplicationCategoryProvider> metadataProviders;

    public ApplicationClassifier(
        IReadOnlyDictionary<string, ApplicationCategory> builtInRules,
        IReadOnlyDictionary<string, ApplicationCategory> overrides,
        IEnumerable<IApplicationCategoryProvider>? metadataProviders = null)
    {
        this.builtInRules = NormalizeRules(builtInRules);
        this.overrides = NormalizeRules(overrides);
        this.metadataProviders = metadataProviders?.ToArray() ?? [];
    }

    public ApplicationCategory Classify(string? executableName, bool isSystemSounds = false,
        ApplicationMetadata? identity = null) => Explain(executableName, isSystemSounds, identity).Category;

    public ClassificationDecision Explain(string? executableName, bool isSystemSounds = false,
        ApplicationMetadata? identity = null)
    {
        var executable = ExecutableNames.Normalize(identity?.ExecutableName ?? executableName);
        if (executable is not null && overrides.TryGetValue(executable, out var category))
            return WithProviderDisplayName(new(category, "User override"), identity);

        if (isSystemSounds || identity?.Kind == ApplicationIdentityKind.SystemSounds)
            return new(ApplicationCategory.System, "Windows system sounds");

        if (executable is not null && builtInRules.TryGetValue(executable, out category))
            return WithProviderDisplayName(new(category, "Built-in executable rule"), identity);

        if (identity is not null)
        {
            var original = ExecutableNames.Normalize(identity.OriginalFilename);
            if (original is not null && builtInRules.TryGetValue(original, out category))
                return WithProviderDisplayName(new(category, "Built-in original executable rule"), identity);

            foreach (var provider in metadataProviders)
            {
                if (provider.Explain(identity) is { } result)
                    return result;
            }
        }

        return new(ApplicationCategory.Other, "No automatic rule matched");
    }

    private ClassificationDecision WithProviderDisplayName(ClassificationDecision decision, ApplicationMetadata? identity)
    {
        if (identity is not null)
        {
            foreach (var provider in metadataProviders)
                if (provider.Explain(identity)?.DisplayName is { } displayName)
                    return decision with { DisplayName = displayName };
        }
        return decision;
    }

    private static Dictionary<string, ApplicationCategory> NormalizeRules(
        IReadOnlyDictionary<string, ApplicationCategory> rules) =>
        rules.ToDictionary(pair => ExecutableNames.Normalize(pair.Key) ??
            throw new ArgumentException($"Invalid executable name '{pair.Key}'.", nameof(rules)), pair => pair.Value);
}
