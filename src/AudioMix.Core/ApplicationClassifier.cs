namespace AudioMix.Core;

public enum ApplicationCategory
{
    Game,
    Chat,
    Media,
    System,
    Other
}

public sealed class ApplicationClassifier
{
    private readonly Dictionary<string, ApplicationCategory> builtInRules;
    private readonly Dictionary<string, ApplicationCategory> overrides;

    public ApplicationClassifier(
        IReadOnlyDictionary<string, ApplicationCategory> builtInRules,
        IReadOnlyDictionary<string, ApplicationCategory> overrides)
    {
        this.builtInRules = new(builtInRules, StringComparer.OrdinalIgnoreCase);
        this.overrides = new(overrides, StringComparer.OrdinalIgnoreCase);
    }

    public ApplicationCategory Classify(string? executableName, bool isSystemSounds = false)
    {
        if (executableName is not null && overrides.TryGetValue(executableName, out var category))
            return category;

        if (isSystemSounds)
            return ApplicationCategory.System;

        return executableName is not null && builtInRules.TryGetValue(executableName, out category)
            ? category
            : ApplicationCategory.Other;
    }
}
