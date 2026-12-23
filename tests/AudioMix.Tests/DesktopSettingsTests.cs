using AudioMix.Application;
using AudioMix.Core;
using Xunit;

namespace AudioMix.Tests;

public sealed class DesktopSettingsTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("audiomix-settings-").FullName;

    [Fact]
    public async Task RoundTripPreservesGeneralDeviceAppearanceWindowAndMixState()
    {
        var path = Path.Combine(directory, "settings.json");
        var store = new JsonDesktopSettings(path);
        var settings = new DesktopSettings
        {
            StartWithWindows = true, StartMinimized = true, MinimizeToTray = true,
            CloseToTray = true, ActivateExistingInstance = false, ConfirmExit = true,
            TrayRightClick = TrayRightClickAction.ContextMenu,
            ExitBehavior = MixerExitBehavior.RestoreOriginal, FollowDefault = false,
            PreferredEndpointId = "stable-device", MeterRate = 17,
            ShowInactive = false, ShowTechnicalDetails = true,
            Hotkeys = new HotkeyPreferences
            {
                BalanceStepPercent = 13, ShowChatMixFeedback = true,
                Bindings = new() { [HotkeyAction.IncreaseGame] = "ctrl+alt+g" }
            },
            Window = new WindowPlacement(-1000, 40, 1000, 720, true),
            Mixer = new StoredMixer
            {
                Balance = 0.75f,
                Applications = new() { ["EXE:DISCORD.EXE"] = new(0.7f, true) },
                Categories = new() { [ApplicationCategory.Chat] = new(0.4f, true) }
            }
        };
        await store.SaveAsync(settings);
        var read = await store.LoadAsync();

        Assert.Equal(settings with { Mixer = read.Settings.Mixer, Hotkeys = read.Settings.Hotkeys }, read.Settings);
        Assert.Equal("Ctrl+Alt+G", read.Settings.Hotkeys.Bindings[HotkeyAction.IncreaseGame]);
        Assert.Equal(13, read.Settings.Hotkeys.BalanceStepPercent);
        Assert.True(read.Settings.Hotkeys.ShowChatMixFeedback);
        Assert.Equal(0.75f, read.Settings.Mixer.Balance);
        Assert.Equal(new StoredLevel(0.7f, true), read.Settings.Mixer.Applications["EXE:DISCORD.EXE"]);
        Assert.Equal(new StoredLevel(0.4f, true), read.Settings.Mixer.Categories[ApplicationCategory.Chat]);
        Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
    }

    [Fact]
    public async Task InvalidFieldsFallBackWithoutTreatingAPidAsAnIdentity()
    {
        var store = new JsonDesktopSettings(Path.Combine(directory, "settings.json"));
        await File.WriteAllTextAsync(store.FilePath, """
            {"Version":1,"MeterRate":41,"FollowDefault":false,"ExitBehavior":500,"TrayRightClick":500,
             "Window":{"Left":0,"Top":0,"Width":-100,"Height":0},
             "Mixer":{"Balance":-1,"Applications":{"12345":{"Volume":1,"Muted":true},"EXE:VLC.EXE":{"Volume":2,"Muted":false},
             "APP:VALID":{"Volume":0.65,"Muted":true}}}}
            """);
        var settings = (await store.LoadAsync()).Settings;

        Assert.Equal(25, settings.MeterRate);
        Assert.True(settings.FollowDefault);
        Assert.Null(settings.Window);
        Assert.Equal(MixerExitBehavior.RemoveMixEffects, settings.ExitBehavior);
        Assert.Equal(TrayRightClickAction.QuickMixer, settings.TrayRightClick);
        Assert.Equal(0.5f, settings.Mixer.Balance);
        Assert.Equal("APP:VALID", Assert.Single(settings.Mixer.Applications).Key);
    }

    [Fact]
    public async Task LegacySettingsDefaultToQuickMixer()
    {
        var store = new JsonDesktopSettings(Path.Combine(directory, "settings.json"));
        await File.WriteAllTextAsync(store.FilePath, """{"Version":1,"CloseToTray":true}""");

        var read = await store.LoadAsync();

        Assert.True(read.Settings.CloseToTray);
        Assert.Equal(TrayRightClickAction.QuickMixer, read.Settings.TrayRightClick);
    }

    [Fact]
    public async Task LegacyCompactPreferenceIsIgnoredWithoutResettingOtherSettings()
    {
        var store = new JsonDesktopSettings(Path.Combine(directory, "settings.json"));
        const string legacy = """
            {"Version":1,"Compact":true,"CloseToTray":true,"TrayRightClick":"ContextMenu",
             "ShowInactive":false,"ShowTechnicalDetails":true,"Mixer":{"Balance":0.75}}
            """;
        await File.WriteAllTextAsync(store.FilePath, legacy);

        var read = await store.LoadAsync();

        Assert.True(read.CanSave);
        Assert.Null(read.Warning);
        Assert.Equal(legacy, await File.ReadAllTextAsync(store.FilePath));
        Assert.True(read.Settings.CloseToTray);
        Assert.Equal(TrayRightClickAction.ContextMenu, read.Settings.TrayRightClick);
        Assert.False(read.Settings.ShowInactive);
        Assert.True(read.Settings.ShowTechnicalDetails);
        Assert.Equal(0.75f, read.Settings.Mixer.Balance);

        await store.SaveAsync(read.Settings);
        Assert.DoesNotContain("\"Compact\"", await File.ReadAllTextAsync(store.FilePath));
        var saved = (await store.LoadAsync()).Settings;
        Assert.Equal(read.Settings with { Mixer = saved.Mixer, Hotkeys = saved.Hotkeys }, saved);
        Assert.Equal(0.75f, saved.Mixer.Balance);
    }

    [Fact]
    public async Task CorruptSettingsAreMovedToBackupAndFutureSettingsAreUntouched()
    {
        var store = new JsonDesktopSettings(Path.Combine(directory, "settings.json"));
        await File.WriteAllTextAsync(store.FilePath, "{broken");
        var recovered = await store.LoadAsync();

        Assert.True(recovered.CanSave);
        Assert.NotNull(recovered.Warning);
        Assert.False(File.Exists(store.FilePath));
        Assert.Equal("{broken", await File.ReadAllTextAsync(Assert.Single(Directory.GetFiles(directory, "*.corrupt-*"))));
        await store.SaveAsync(recovered.Settings);

        const string future = """{"Version":99,"NewSettings":true}""";
        await File.WriteAllTextAsync(store.FilePath, future);
        Assert.False((await store.LoadAsync()).CanSave);
        await Assert.ThrowsAnyAsync<System.Text.Json.JsonException>(() => store.SaveAsync(new()));
        Assert.Equal(future, await File.ReadAllTextAsync(store.FilePath));
    }

    [Fact]
    public async Task ResetAllOverridesUsesExistingStoreAndKeepsCorruptData()
    {
        var path = Path.Combine(directory, "classification-overrides.json");
        var store = new JsonClassificationPreferences(path);
        await store.SetOverrideAsync("discord", ApplicationCategory.Media);
        await store.SetOverrideAsync("chrome.exe", ApplicationCategory.Game);
        await store.ResetAllAsync();
        Assert.Empty(await store.LoadAsync());

        await File.WriteAllTextAsync(path, "{");
        await Assert.ThrowsAnyAsync<System.Text.Json.JsonException>(() => store.ResetAllAsync());
        Assert.Equal("{", await File.ReadAllTextAsync(path));
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);
}
