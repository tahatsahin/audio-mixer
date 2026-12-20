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
        ApplicationMetadata? identity = null)
    {
        var executable = ExecutableNames.Normalize(identity?.ExecutableName ?? executableName);
        if (executable is not null && overrides.TryGetValue(executable, out var category))
            return category;

        if (isSystemSounds || identity?.Kind == ApplicationIdentityKind.SystemSounds)
            return ApplicationCategory.System;

        if (executable is not null && builtInRules.TryGetValue(executable, out category))
            return category;

        if (identity is not null)
        {
            foreach (var provider in metadataProviders)
            {
                if (provider.Classify(identity) is { } result)
                    return result;
            }

            var original = ExecutableNames.Normalize(identity.OriginalFilename);
            if (original is not null && builtInRules.TryGetValue(original, out category))
                return category;
        }

        return ApplicationCategory.Other;
    }

    private static Dictionary<string, ApplicationCategory> NormalizeRules(
        IReadOnlyDictionary<string, ApplicationCategory> rules) =>
        rules.ToDictionary(pair => ExecutableNames.Normalize(pair.Key) ??
            throw new ArgumentException($"Invalid executable name '{pair.Key}'.", nameof(rules)), pair => pair.Value);
}
