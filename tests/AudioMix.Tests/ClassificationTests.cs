using AudioMix.Application;
using AudioMix.Core;
using Xunit;

namespace AudioMix.Tests;

public sealed class ClassificationTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("audiomix-classification-").FullName;

    private string PreferencesPath => Path.Combine(directory, "preferences", "classification-overrides.json");

    [Theory]
    [InlineData("CS2.EXE", ApplicationCategory.Game)]
    [InlineData("discord.exe", ApplicationCategory.Chat)]
    [InlineData("SPOTIFY.exe", ApplicationCategory.Media)]
    [InlineData("CHROME.EXE", ApplicationCategory.Media)]
    [InlineData(" chrome ", ApplicationCategory.Media)]
    [InlineData("DOTA2", ApplicationCategory.Game)]
    [InlineData("firefox", ApplicationCategory.Media)]
    [InlineData("OBs64.exe", ApplicationCategory.Media)]
    [InlineData("systemsettings.EXE", ApplicationCategory.System)]
    [InlineData("unknown.exe", ApplicationCategory.Other)]
    [InlineData("discord-helper.exe", ApplicationCategory.Other)]
    [InlineData(null, ApplicationCategory.Other)]
    public async Task BuiltInRulesMatchExactExecutableNamesIgnoringCase(
        string? executable, ApplicationCategory expected)
    {
        var classifier = await CreateClassification().LoadClassifierAsync();
        Assert.Equal(expected, classifier.Classify(executable));
    }

    [Fact]
    public async Task ChromeOverrideStillTakesPrecedenceOverMediaDefault()
    {
        var preferences = new JsonClassificationPreferences(PreferencesPath);
        await preferences.SetOverrideAsync("CHROME.exe", ApplicationCategory.Other);
        var classifier = await CreateClassification().LoadClassifierAsync();

        Assert.Equal(ApplicationCategory.Other, classifier.Classify("chrome.exe"));
        Assert.Equal(ApplicationCategory.Other, (await preferences.LoadAsync())["Chrome.exe"]);
    }

    [Fact]
    public async Task SystemSoundsAreClassifiedWithoutAnExecutable()
    {
        var classifier = await CreateClassification().LoadClassifierAsync();
        Assert.Equal(ApplicationCategory.System, classifier.Classify(null, isSystemSounds: true));
    }

    [Fact]
    public async Task OverridesPersistAcrossInstancesAndRemovalRestoresBuiltInRule()
    {
        var preferences = new JsonClassificationPreferences(PreferencesPath);
        Assert.Empty(await preferences.LoadAsync());

        await preferences.SetOverrideAsync("DISCORD.EXE", ApplicationCategory.Media);
        await preferences.SetOverrideAsync("unknown.exe", ApplicationCategory.Game);
        await preferences.SetOverrideAsync("discord.exe", ApplicationCategory.Other);

        var reloaded = new JsonClassificationPreferences(PreferencesPath);
        Assert.Equal(2, (await reloaded.LoadAsync()).Count);
        var classifier = await new SessionClassification(reloaded).LoadClassifierAsync();
        Assert.Equal(ApplicationCategory.Other, classifier.Classify("Discord.exe"));
        Assert.Equal(ApplicationCategory.Game, classifier.Classify("UNKNOWN.EXE"));

        await reloaded.SetOverrideAsync("discord.EXE", null);
        var afterRemoval = await CreateClassification().LoadClassifierAsync();
        Assert.Equal(ApplicationCategory.Chat, afterRemoval.Classify("discord.exe"));
        Assert.Equal(ApplicationCategory.Game, afterRemoval.Classify("unknown.exe"));
    }

    [Fact]
    public async Task SessionsFromDifferentProcessesAndEndpointsKeepTheirKeysAndShareAnOverride()
    {
        var preferences = new JsonClassificationPreferences(PreferencesPath);
        await preferences.SetOverrideAsync("Discord.exe", ApplicationCategory.Media);
        PlaybackSession[] sessions =
        [
            new(new SessionKey("speakers", "first"), 101, "Discord.exe", false, SessionState.Active, 1, false),
            new(new SessionKey("headphones", "second"), 202, "DISCORD.EXE", false, SessionState.Inactive, 0.5f, true)
        ];

        var results = await CreateClassification().ClassifyAsync(sessions);

        Assert.Equal(sessions, results.Select(result => result.Session));
        Assert.All(results, result => Assert.Equal(ApplicationCategory.Media, result.Category));
    }

    [Theory]
    [InlineData("{\"discord.exe\": \"Chat\", \"DISCORD.EXE\": \"Game\"}")]
    [InlineData("{\"discord.exe\": \"Chat\", \"DISCORD\": \"Game\"}")]
    [InlineData("{\"discord.exe\": 1}")]
    [InlineData("{\"discord.exe\": \"Unknown\"}")]
    [InlineData("{")]
    public async Task InvalidPreferencesAreReportedAndNeverOverwritten(string json)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(PreferencesPath)!);
        await File.WriteAllTextAsync(PreferencesPath, json);
        var preferences = new JsonClassificationPreferences(PreferencesPath);

        await Assert.ThrowsAnyAsync<System.Text.Json.JsonException>(() => preferences.LoadAsync());
        await Assert.ThrowsAnyAsync<System.Text.Json.JsonException>(() =>
            preferences.SetOverrideAsync("discord.exe", ApplicationCategory.Media));
        Assert.Equal(json, await File.ReadAllTextAsync(PreferencesPath));
    }

    [Theory]
    [InlineData("")]
    [InlineData(".exe")]
    [InlineData("C:\\Apps\\discord.exe")]
    public async Task OverridesRequireExecutableFilenames(string name)
    {
        var preferences = new JsonClassificationPreferences(PreferencesPath);
        await Assert.ThrowsAsync<ArgumentException>(() =>
            preferences.SetOverrideAsync(name, ApplicationCategory.Media));
        Assert.False(File.Exists(PreferencesPath));
    }

    private SessionClassification CreateClassification() =>
        new(new JsonClassificationPreferences(PreferencesPath));

    public void Dispose() => Directory.Delete(directory, recursive: true);
}
