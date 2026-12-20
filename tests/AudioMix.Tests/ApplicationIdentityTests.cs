using AudioMix.Application;
using AudioMix.Core;
using Xunit;

namespace AudioMix.Tests;

public sealed class ApplicationIdentityTests
{
    [Theory]
    [InlineData("chrome.exe", "Google Chrome")]
    [InlineData("discord.exe", "Discord")]
    [InlineData("spotify.exe", "Spotify")]
    [InlineData("dota2.exe", "Dota 2")]
    [InlineData("lghub_agent.exe", "Logitech G HUB")]
    public void MaintainedNamesSurviveMissingFileMetadata(string executable, string name)
    {
        var identity = ApplicationIdentityResolver.Resolve(101, executablePath: @"C:\Apps\" + executable);

        Assert.Equal(name, identity.DisplayName);
        Assert.Equal(executable, identity.ExecutableName);
        Assert.Equal(101u, identity.ProcessId);
        Assert.Equal(executable[..^4], identity.ProcessName);
    }

    [Fact]
    public void FriendlyNameUsesDescriptionThenProductThenProcessName()
    {
        var identity = ApplicationIdentityResolver.Resolve(101, executablePath: @"C:\Apps\custom.exe",
            productName: " Custom Player ", fileDescription: " Playback Tool ", originalFilename: "Player.exe");

        Assert.Equal("Playback Tool", identity.DisplayName);
        Assert.Equal("Custom Player", identity.ProductName);
        Assert.Equal("Playback Tool", identity.FileDescription);
        Assert.Equal("Player.exe", identity.OriginalFilename);
        Assert.Equal(@"C:\Apps\custom.exe", identity.ExecutablePath);
        Assert.Equal("Custom Player", ApplicationIdentityResolver.Resolve(102,
            processName: "custom", productName: "Custom Player").DisplayName);
        Assert.Equal("custom", ApplicationIdentityResolver.Resolve(102, processName: "custom").DisplayName);
    }

    [Fact]
    public void DesktopIdentityUsesPathAcrossProcessesAndSeparatesEqualBasenames()
    {
        var first = ApplicationIdentityResolver.Resolve(101, executablePath: @"C:\Apps\custom.exe");
        var second = ApplicationIdentityResolver.Resolve(202, executablePath: @"c:\APPS\CUSTOM.EXE");
        var unrelated = ApplicationIdentityResolver.Resolve(303, executablePath: @"C:\Other\custom.exe");

        Assert.Equal(MixApplicationId.FromSession(Session(first, "one")), MixApplicationId.FromSession(Session(second, "two")));
        Assert.NotEqual(MixApplicationId.FromSession(Session(first, "one")), MixApplicationId.FromSession(Session(unrelated, "three")));
    }

    [Fact]
    public void PackagedApplicationIdSurvivesProcessAndInstallLocationChanges()
    {
        var first = ApplicationIdentityResolver.Resolve(101, executablePath: @"C:\Store\Version1\player.exe",
            applicationUserModelId: "Example.Player_family!Player", packageFamilyName: "Example.Player_family");
        var second = ApplicationIdentityResolver.Resolve(202, executablePath: @"D:\Store\Version2\player.exe",
            applicationUserModelId: "example.player_family!PLAYER", packageFamilyName: "example.player_family");

        Assert.Equal(ApplicationIdentityKind.Packaged, first.Kind);
        Assert.Equal("Example.Player_family", first.PackageFamilyName);
        Assert.Equal(first.StableId, second.StableId);
    }

    [Fact]
    public void UnresolvedAndSystemSessionsUseAppropriateFallbacksWithoutSharingUnknownControls()
    {
        var unknown = ApplicationIdentityResolver.Resolve(999);
        var inaccessible = ApplicationIdentityResolver.Resolve(888, inaccessible: true);
        var system = ApplicationIdentityResolver.Resolve(0, isSystemSounds: true);

        Assert.Equal(ApplicationIdentityKind.Unknown, unknown.Kind);
        Assert.Null(unknown.StableId);
        Assert.Equal(ApplicationIdentityKind.Inaccessible, inaccessible.Kind);
        Assert.Equal("Inaccessible application", inaccessible.DisplayName);
        Assert.Equal(ApplicationIdentityKind.SystemSounds, system.Kind);
        Assert.Equal("System Sounds", system.DisplayName);
        Assert.NotEqual(MixApplicationId.FromSession(Session(unknown, "one")),
            MixApplicationId.FromSession(Session(unknown, "two")));
    }

    [Fact]
    public async Task ClassificationPriorityIsOverrideThenBuiltInThenProvidersAndOriginalFilename()
    {
        var directory = Directory.CreateTempSubdirectory("audiomix-identity-");
        try
        {
            var preferences = new JsonClassificationPreferences(Path.Combine(directory.FullName, "overrides.json"));
            await preferences.SetOverrideAsync("Chrome", ApplicationCategory.Other);
            var app = ApplicationIdentityResolver.Resolve(101, executablePath: @"C:\Apps\chrome.exe",
                originalFilename: "discord.exe");
            var renamed = ApplicationIdentityResolver.Resolve(202, executablePath: @"C:\Apps\custom.exe",
                originalFilename: "discord");
            var packaged = ApplicationIdentityResolver.Resolve(303, applicationUserModelId: "Example.Player!App");
            var unidentified = ApplicationIdentityResolver.Resolve(404, processName: "custom",
                fileDescription: "Streaming Game Chat");
            var service = new SessionClassification(preferences, [new ExamplePackageProvider()]);

            Assert.Equal(ApplicationCategory.Other, (await service.LoadClassifierAsync()).Classify(null, identity: app));
            await preferences.SetOverrideAsync("CHROME.EXE", null);
            var automatic = await service.LoadClassifierAsync();

            Assert.Empty(await preferences.LoadAsync());
            Assert.Equal(ApplicationCategory.Media, automatic.Classify(null, identity: app));
            Assert.Equal(ApplicationCategory.Chat, automatic.Classify(null, identity: renamed));
            Assert.Equal(ApplicationCategory.Media, automatic.Classify(null, identity: packaged));
            Assert.Equal(ApplicationCategory.Other, automatic.Classify(null, identity: unidentified));
        }
        finally { directory.Delete(recursive: true); }
    }

    [Fact]
    public async Task ResetMatchesLegacyKeysAndPreservesOtherOverrides()
    {
        var directory = Directory.CreateTempSubdirectory("audiomix-overrides-");
        try
        {
            var path = Path.Combine(directory.FullName, "overrides.json");
            await File.WriteAllTextAsync(path, """{"Discord.EXE":"Game","Chrome":"Chat"}""");
            var preferences = new JsonClassificationPreferences(path);
            var service = new SessionClassification(preferences);

            Assert.Equal(ApplicationCategory.Chat, (await service.LoadClassifierAsync()).Classify("CHROME.exe"));
            await preferences.SetOverrideAsync("Chrome.exe", null);

            var remaining = Assert.Single(await preferences.LoadAsync());
            Assert.Equal("Discord.EXE", remaining.Key);
            Assert.Equal(ApplicationCategory.Game, remaining.Value);
            Assert.Equal(ApplicationCategory.Media, (await service.LoadClassifierAsync()).Classify("chrome"));
        }
        finally { directory.Delete(recursive: true); }
    }

    private static PlaybackSession Session(ApplicationMetadata identity, string instance) =>
        new(new SessionKey("test", instance), identity.ProcessId, identity.ExecutableName,
            identity.Kind == ApplicationIdentityKind.SystemSounds, SessionState.Active, 1f, false)
            { Identity = identity };

    private sealed class ExamplePackageProvider : IApplicationCategoryProvider
    {
        public ApplicationCategory? Classify(ApplicationMetadata identity) =>
            identity.ApplicationUserModelId == "Example.Player!App" ? ApplicationCategory.Media : null;
    }
}
