using AudioMix.Core;

namespace AudioMix.Application;

public interface IClassificationPreferences
{
    Task<IReadOnlyDictionary<string, ApplicationCategory>> LoadAsync(
        CancellationToken cancellationToken = default);

    // A null category removes the override.
    Task SetOverrideAsync(string executableName, ApplicationCategory? category,
        CancellationToken cancellationToken = default);
}

public sealed record ClassifiedSession(PlaybackSession Session, ApplicationCategory Category);

public sealed class SessionClassification(IClassificationPreferences preferences)
{
    private static readonly Lazy<Task<Dictionary<string, ApplicationCategory>>> BuiltInRules =
        new(LoadBuiltInRulesAsync);

    public async Task<ApplicationClassifier> LoadClassifierAsync(CancellationToken cancellationToken = default)
    {
        var builtInRules = await BuiltInRules.Value.WaitAsync(cancellationToken).ConfigureAwait(false);
        var overrides = await preferences.LoadAsync(cancellationToken).ConfigureAwait(false);
        return new ApplicationClassifier(builtInRules, overrides);
    }

    public async Task<IReadOnlyList<ClassifiedSession>> ClassifyAsync(
        IReadOnlyList<PlaybackSession> sessions, CancellationToken cancellationToken = default)
    {
        var classifier = await LoadClassifierAsync(cancellationToken).ConfigureAwait(false);
        return sessions.Select(session => new ClassifiedSession(session,
            classifier.Classify(session.ExecutableName, session.IsSystemSounds))).ToArray();
    }

    private static async Task<Dictionary<string, ApplicationCategory>> LoadBuiltInRulesAsync()
    {
        using var stream = typeof(SessionClassification).Assembly
            .GetManifestResourceStream("AudioMix.Application.ClassificationRules.json")
            ?? throw new InvalidOperationException("The built-in classification rules are missing.");
        return await ClassificationRules.ReadAsync(stream, CancellationToken.None).ConfigureAwait(false);
    }
}
