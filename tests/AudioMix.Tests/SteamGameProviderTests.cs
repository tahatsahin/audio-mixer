using AudioMix.Application;
using AudioMix.Core;
using Xunit;

namespace AudioMix.Tests;

public sealed class SteamGameProviderTests : IDisposable
{
    private readonly string workspace = Directory.CreateTempSubdirectory("audiomix-steam-").FullName;

    [Fact]
    public async Task DiscoversMuckFpsChessAndAnUnknownGameAcrossLocalLibraries()
    {
        var client = Path.Combine(workspace, "Steam custom install");
        var secondary = Path.Combine(workspace, "Game Library", "Custom Steam Storage");
        var legacy = Path.Combine(workspace, "Legacy Library");
        Write(Path.Combine(client, "steamapps", "libraryfolders.vdf"), $$"""
            // Steam libraries
            "libraryfolders"
            {
                "0" { "path" "{{VdfPath(client)}}" }
                "1" { "path" "{{VdfPath(secondary)}}" "apps" { "2021910" "0" } }
                "2" "{{VdfPath(legacy)}}"
            }
            """);
        var muck = Install(client, 1625450, "Muck", "Muck.exe");
        var chess = Install(secondary, 2021910, "FPS Chess", Path.Combine("FPSChess", "Binaries", "Win64", "FPSChess-Win64-Shipping.exe"));
        var unknown = Install(legacy, 8675309, "An Unlisted Game", "different-name.exe");
        var service = Service(new SteamGameProvider(() => [client]));
        var classifier = await service.LoadClassifierAsync();

        AssertGame(classifier, muck.ToUpperInvariant().Replace('\\', '/'), "1625450");
        AssertGame(classifier, chess, "2021910");
        var chessMetadata = Identity(chess) with { DisplayName = "FPS Chess x64 Shipping" };
        Assert.Equal("FPS Chess", classifier.Explain(null, identity: chessMetadata).DisplayName);
        AssertGame(classifier, unknown, "8675309");
        Assert.Equal(ApplicationCategory.Other, classifier.Classify("Muck.exe"));

        var identity = Identity(chess);
        PlaybackSession[] sessions =
        [
            new(new("device", "first"), 1, identity.ExecutableName, false, SessionState.Active, 1, false) { Identity = identity },
            new(new("device", "second"), 1, identity.ExecutableName, false, SessionState.Active, 0.5f, false) { Identity = identity }
        ];
        var classified = await service.ClassifyAsync(sessions);
        Assert.Equal(sessions, classified.Select(item => item.Session));
        Assert.All(classified, item => Assert.Equal("2021910", item.Decision.ProviderApplicationId));
    }

    [Fact]
    public async Task RequiresDirectoryBoundariesAndTheActualSessionExecutable()
    {
        var path = Install(workspace, 11, "Muck", "Muck.exe");
        var classifier = await Service(new SteamGameProvider(() => [workspace])).LoadClassifierAsync();
        var adjacent = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(path))!, "Muck Backup", "Muck.exe");

        AssertOther(classifier, Identity(adjacent));
        AssertOther(classifier, Identity(Path.Combine(workspace, "unrelated.exe")));
        AssertOther(classifier, Identity(adjacent) with { MainExecutablePath = path });
        AssertOther(classifier, Identity(path) with { ExecutableName = "different.exe" });
        AssertOther(classifier, ApplicationIdentityResolver.Resolve(4, processName: "Muck", inaccessible: true));
    }

    [Theory]
    [InlineData("steam.exe", null, null)]
    [InlineData("steamwebhelper.exe", null, null)]
    [InlineData("vendor-launcher.exe", null, null)]
    [InlineData("UnityCrashHandler64.exe", null, null)]
    [InlineData("game-updater.exe", null, null)]
    [InlineData("vc_redist.x64.exe", null, null)]
    [InlineData("game-backgroundservice.exe", null, null)]
    [InlineData("support-tool.exe", "Steam Client WebHelper", "steamwebhelper.exe")]
    [InlineData("unlisted.exe", "Example Voice Chat", null)]
    [InlineData("tool.exe", "Background service", null)]
    public async Task AuxiliaryExecutablesStayOutsideGameEvenInsideAGameDirectory(
        string filename, string? description, string? originalFilename)
    {
        var game = Install(workspace, 11, "Example Game", "game.exe");
        var classifier = await Service(new SteamGameProvider(() => [workspace])).LoadClassifierAsync();
        var path = Path.Combine(Path.GetDirectoryName(game)!, filename);
        AssertOther(classifier, Identity(path) with { FileDescription = description, OriginalFilename = originalFilename });
        AssertOther(classifier, Identity(Path.Combine(workspace, filename)));
    }

    [Fact]
    public async Task UserOverridesAndKnownApplicationsRetainPriority()
    {
        var game = Install(workspace, 11, "Example Game", "game.exe");
        var preferences = Preferences();
        await preferences.SetOverrideAsync("GAME", ApplicationCategory.Other);
        await preferences.SetOverrideAsync("steamwebhelper", ApplicationCategory.Game);
        var service = new SessionClassification(preferences, [new SteamGameProvider(() => [workspace])]);
        var classifier = await service.LoadClassifierAsync();
        var overridden = classifier.Explain(null, identity: Identity(game));
        Assert.Equal(ApplicationCategory.Other, overridden.Category);
        Assert.Equal("User override", overridden.Reason);
        Assert.Equal("Example Game", overridden.DisplayName);
        Assert.Equal(ApplicationCategory.Game, classifier.Classify(null,
            identity: Identity(Path.Combine(workspace, "steamwebhelper.exe"))));
        Assert.Equal(ApplicationCategory.Chat, classifier.Classify(null,
            identity: Identity(Path.Combine(Path.GetDirectoryName(game)!, "renamed.exe")) with { OriginalFilename = "Discord.exe" }));

        await preferences.SetOverrideAsync("game", null);
        classifier = await service.LoadClassifierAsync();
        AssertGame(classifier, game, "11");
        Assert.Equal(ApplicationCategory.Game, (await preferences.LoadAsync())["steamwebhelper.exe"]);
    }

    [Fact]
    public async Task MissingSteamAndInvalidMetadataFallBackWithoutHidingOtherGames()
    {
        var identity = Identity(Path.Combine(workspace, "No Steam", "game.exe"));
        var noSteam = await Service(new SteamGameProvider(() => [])).LoadClassifierAsync();
        AssertOther(noSteam, identity);

        var valid = Install(workspace, 11, "Valid Game", "valid.exe");
        var broken = Install(workspace, 12, "Broken Game", "broken.exe");
        var wrongId = Install(workspace, 13, "Wrong ID", "wrong.exe");
        var unfinished = Install(workspace, 14, "Unfinished Game", "game.exe", state: 2);
        var tool = Install(workspace, 15, "Example Dedicated Server", "server.exe");
        var ghost = Install(workspace, 16, "Removed Directory", "game.exe");
        var ambiguous = Install(workspace, 17, "Shared Directory", "game.exe");
        Install(workspace, 18, "Shared Directory", "other.exe");
        Directory.Delete(Path.GetDirectoryName(ghost)!, recursive: true);
        Write(Manifest(workspace, 12), """ "AppState" { "appid" "12" """);
        Write(Manifest(workspace, 13), """ "AppState" { "appid" "99" "StateFlags" "4" "installdir" "Wrong ID" } """);
        Write(Manifest(workspace, 19), """ "AppState" { "appid" "19" "StateFlags" "4" "installdir" ".." } """);
        Write(Path.Combine(workspace, "steamapps", "libraryfolders.vdf"), """ "libraryfolders" { "1" { """);

        var classifier = await Service(new SteamGameProvider(() => [workspace])).LoadClassifierAsync();
        AssertGame(classifier, valid, "11");
        foreach (var rejected in new[] { broken, wrongId, unfinished, tool, ghost, ambiguous,
                     Path.Combine(workspace, "steamapps", "outside-common.exe") })
            AssertOther(classifier, Identity(rejected));
    }

    [Fact]
    public async Task CacheRefreshAddsNewLibrariesAndDropsRemovedManifests()
    {
        var clock = new TestClock();
        var rootLookups = 0;
        var provider = new SteamGameProvider(() =>
        {
            Interlocked.Increment(ref rootLookups);
            return [workspace];
        }, clock);
        var service = Service(provider);
        var old = Install(workspace, 11, "Old Game", "old.exe");
        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => provider.RefreshAsync(default)));
        var classifier = await service.LoadClassifierAsync();
        AssertGame(classifier, old, "11");
        Assert.Equal(1, rootLookups);

        var newLibrary = Path.Combine(workspace, "New Library");
        var added = Install(newLibrary, 12, "New Game", "new.exe");
        Write(Path.Combine(workspace, "steamapps", "libraryfolders.vdf"),
            $$""" "libraryfolders" { "1" { "path" "{{VdfPath(newLibrary)}}" } } """);
        File.Delete(Manifest(workspace, 11));
        await service.LoadClassifierAsync();
        AssertGame(classifier, old, "11");
        AssertOther(classifier, Identity(added));
        Assert.Equal(1, rootLookups);

        clock.Advance(TimeSpan.FromSeconds(31));
        await service.LoadClassifierAsync();
        AssertOther(classifier, Identity(old));
        AssertGame(classifier, added, "12");
        Assert.Equal(2, rootLookups);
    }

    private static ApplicationMetadata Identity(string path) => ApplicationIdentityResolver.Resolve(1, executablePath: path);

    private static void AssertGame(ApplicationClassifier classifier, string path, string id)
    {
        var result = classifier.Explain(null, identity: Identity(path));
        Assert.Equal(ApplicationCategory.Game, result.Category);
        Assert.Equal("Steam", result.Provider);
        Assert.Equal(id, result.ProviderApplicationId);
        Assert.Contains("install directory", result.Reason);
    }

    private static void AssertOther(ApplicationClassifier classifier, ApplicationMetadata identity) =>
        Assert.Equal(ApplicationCategory.Other, classifier.Classify(null, identity: identity));

    private SessionClassification Service(SteamGameProvider provider) => new(Preferences(), [provider]);

    private JsonClassificationPreferences Preferences() => new(Path.Combine(workspace, "overrides.json"));

    private static string Manifest(string library, uint id) =>
        Path.Combine(library, "steamapps", $"appmanifest_{id}.acf");

    private static string Install(string library, uint id, string folder, string executable, uint state = 4)
    {
        Write(Manifest(library, id), $$"""
            "AppState" { "appid" "{{id}}" "StateFlags" "{{state}}" "installdir" "{{folder}}" "name" "{{folder}}" }
            """);
        var path = Path.Combine(library, "steamapps", "common", folder, executable);
        Write(path, "");
        return path;
    }

    private static void Write(string path, string contents)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, contents);
    }

    private static string VdfPath(string path) => path.Replace("\\", "\\\\", StringComparison.Ordinal);

    private sealed class TestClock : TimeProvider
    {
        private long timestamp;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Volatile.Read(ref timestamp);
        public void Advance(TimeSpan interval) => Interlocked.Add(ref timestamp, interval.Ticks);
    }

    public void Dispose() => Directory.Delete(workspace, recursive: true);
}
