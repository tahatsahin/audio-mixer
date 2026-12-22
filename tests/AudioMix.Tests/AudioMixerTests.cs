using System.Threading.Channels;
using AudioMix.Application;
using AudioMix.Core;
using Xunit;

namespace AudioMix.Tests;

public sealed class AudioMixerTests
{
    [Fact]
    public async Task SessionPreferencesSurviveHostRestartAndNeverPersistUnidentifiedSessions()
    {
        var known = CreateSession("discord", "known", 0.8f);
        var unknown = CreateSession(null, "temporary", 0.4f);
        var firstEngine = new FakeEngine(known, unknown);
        using var first = CreateMixer(firstEngine);
        await first.SetApplicationAsync(MixApplicationId.FromSession(known), new MixLevel(0.7f), muted: true);
        await first.SetCategoryAsync(ApplicationCategory.Chat, new MixLevel(0.5f), muted: true);
        var state = await first.SetBalanceAsync(new MixLevel(0.75f));
        Assert.Equal("EXE:DISCORD.EXE", Assert.Single(state.Mixer.Applications).Key);

        var secondEngine = new FakeEngine(known with { Key = new SessionKey("speakers", "new"), ProcessId = 200 });
        using var second = new AudioMixer(secondEngine, new SessionClassification(new NoOverrides()), saved: state.Mixer);
        var restored = Assert.Single((await second.RefreshAsync()).Sessions);
        Assert.Equal(0.7f, restored.Application.Volume.Value);
        Assert.True(restored.Application.IsMuted);
        Assert.True(restored.CategoryControls.IsMuted);
        Assert.Equal(0.175f, restored.Effective.Volume.Value);

        var reset = await second.ResetMixerAsync();
        Assert.Equal(0.5f, reset.Balance.Value);
        Assert.Empty(reset.Categories);
        Assert.Equal(MixControls.Default, Assert.Single(reset.Sessions).Application);
    }

    [Fact]
    public async Task VersionedInstallRestoresLegacyPreferencesFromTheSameRoot()
    {
        var identity = ApplicationIdentityResolver.Resolve(21,
            executablePath: @"C:\Apps\Discord\app-1.0.100\Discord.exe");
        var session = CreateSession("Discord.exe", "updated", 1f) with { Identity = identity };
        var saved = new StoredMixer
        {
            Applications = new()
            {
                [@"PATH:C:\APPS\DISCORD\APP-1.0.9\DISCORD.EXE"] = new(0.9f, false),
                [@"PATH:C:\APPS\DISCORD\APP-1.0.80\DISCORD.EXE"] = new(0.6f, true),
                [@"PATH:D:\APPS\DISCORD\APP-1.0.99\DISCORD.EXE"] = new(0.1f, false)
            }
        };
        using var mixer = new AudioMixer(new FakeEngine(session), new SessionClassification(new NoOverrides()), saved: saved);

        var snapshot = await mixer.RefreshAsync();
        var mixed = Assert.Single(snapshot.Sessions);
        Assert.Equal(ApplicationCategory.Chat, mixed.Category);
        Assert.Equal(new MixControls(new MixLevel(0.6f), true), mixed.Application);
        Assert.Equal(new StoredLevel(0.6f, true), snapshot.Mixer.Applications[identity.StableId!]);
        Assert.Equal(new StoredLevel(0.1f, false),
            snapshot.Mixer.Applications[@"PATH:D:\APPS\DISCORD\APP-1.0.99\DISCORD.EXE"]);
    }

    [Theory]
    [InlineData(MixerExitBehavior.RemoveMixEffects, false)]
    [InlineData(MixerExitBehavior.RemoveMixEffects, true)]
    [InlineData(MixerExitBehavior.RestoreOriginal, false)]
    [InlineData(MixerExitBehavior.LeaveOutput, false)]
    public async Task ExitKeepsTheNewestWindowsVolumeEditAcrossSessions(MixerExitBehavior behavior, bool reverse)
    {
        var first = CreateSession("discord.exe", "first", 0.8f);
        var second = CreateSession("discord.exe", "second", 0.8f);
        var engine = reverse ? new FakeEngine(second, first) : new FakeEngine(first, second);
        using var mixer = CreateMixer(engine);
        await mixer.SetCategoryAsync(ApplicationCategory.Chat, new MixLevel(0.5f));

        engine.ExternalVolume(second.Key, 0.3f);
        engine.ExternalVolume(first.Key, 0.6f);

        var saved = await mixer.FinishAsync(behavior);
        Assert.Equal(0.6f, saved.Applications["EXE:DISCORD.EXE"].Volume);
        Assert.Equal(0.6f, engine.Sessions[first.Key].Volume);
        Assert.Equal(0.3f, engine.Sessions[second.Key].Volume);
    }

    [Fact]
    public async Task RestoreOriginalDoesNotOverwriteAChangeWaitingForItsWindowsNotification()
    {
        var session = CreateSession("discord", "chat", 0.8f);
        var engine = new FakeEngine(session);
        using var mixer = CreateMixer(engine);
        await mixer.SetCategoryAsync(ApplicationCategory.Chat, new MixLevel(0.5f), muted: true);
        engine.Sessions[session.Key] = engine.Sessions[session.Key] with { Volume = 0.67f, IsMuted = false };
        var writes = engine.VolumeWrites;
        var muteWrites = engine.MuteWrites;

        var saved = await mixer.FinishAsync(MixerExitBehavior.RestoreOriginal);

        Assert.Equal(0.67f, engine.Sessions[session.Key].Volume);
        Assert.False(engine.Sessions[session.Key].IsMuted);
        Assert.Equal(writes, engine.VolumeWrites);
        Assert.Equal(muteWrites, engine.MuteWrites);
        Assert.Equal(new StoredLevel(0.67f, false), saved.Applications["EXE:DISCORD.EXE"]);
    }

    [Theory]
    [InlineData(MixerExitBehavior.RemoveMixEffects, 0.7f)]
    [InlineData(MixerExitBehavior.RestoreOriginal, 0.8f)]
    [InlineData(MixerExitBehavior.LeaveOutput, 0.35f)]
    public async Task ExitModeAppliesOnlyToOwnedOutputAndKeepsPersistedBase(MixerExitBehavior behavior, float output)
    {
        var session = CreateSession("discord", "chat", 0.8f);
        var engine = new FakeEngine(session);
        using var mixer = CreateMixer(engine);
        await mixer.SetApplicationAsync(MixApplicationId.FromSession(session), new MixLevel(0.7f), muted: true);
        await mixer.SetCategoryAsync(ApplicationCategory.Chat, new MixLevel(0.5f));

        var state = await mixer.FinishAsync(behavior);

        Assert.Equal(output, engine.Sessions[session.Key].Volume);
        Assert.Equal(behavior != MixerExitBehavior.RestoreOriginal, engine.Sessions[session.Key].IsMuted);
        Assert.Equal(new StoredLevel(0.7f, true), state.Applications["EXE:DISCORD.EXE"]);
    }

    [Fact]
    public async Task FollowModeTracksPlaybackRoleAndRestoresThePreviousEndpoint()
    {
        var speakers = CreateSession("cs2", "speakers-instance", 0.8f);
        var headset = CreateSession("discord", "headset-instance", 0.6f, endpoint: "headset");
        var engine = new FakeEngine(speakers, headset)
        {
            Devices =
            [
                new("speakers", "Speakers", true) { MasterVolume = 0.2f },
                new("headset", "Headset", false) { IsDefaultCommunications = true }
            ]
        };
        using var mixer = new AudioMixer(engine, new SessionClassification(new NoOverrides()),
            PlaybackSelection.FollowDefault);

        var first = await mixer.SetBalanceAsync(new MixLevel(0.25f));
        Assert.Equal("speakers", first.MonitoredEndpointId);
        Assert.Equal(speakers.Key, Assert.Single(first.Sessions).Session.Key);
        Assert.Equal(1, first.OtherEndpointSessionCount);
        Assert.Equal(0.4f, engine.Sessions[speakers.Key].Volume);
        Assert.Equal(0.6f, engine.Sessions[headset.Key].Volume);

        await mixer.SetCategoryAsync(ApplicationCategory.Game, muted: true);
        engine.Devices = [new("speakers", "Speakers", false), new("headset", "Headset", true)];
        var switched = await mixer.SetBalanceAsync(new MixLevel(0.75f));
        Assert.Equal("headset", switched.MonitoredEndpointId);
        Assert.Equal(headset.Key, Assert.Single(switched.Sessions).Session.Key);
        Assert.Equal(0.8f, engine.Sessions[speakers.Key].Volume);
        Assert.False(engine.Sessions[speakers.Key].IsMuted);
        Assert.Equal(0.3f, engine.Sessions[headset.Key].Volume);
    }

    [Fact]
    public async Task ManualSelectionWaitsForItsOwnEndpointWithoutFallingBack()
    {
        var local = CreateSession("discord", "local", 0.8f);
        var remote = CreateSession("discord", "remote", 0.6f, endpoint: "usb");
        var engine = new FakeEngine(local)
        {
            Devices = [new("speakers", "Speakers", true), new("usb", "USB headset", false) { IsAvailable = false }]
        };
        using var mixer = new AudioMixer(engine, new SessionClassification(new NoOverrides()),
            PlaybackSelection.FollowDefault);
        await mixer.SetCategoryAsync(ApplicationCategory.Chat, new MixLevel(0.5f));
        var disconnected = await mixer.SelectPlaybackEndpointAsync(new("usb"));
        Assert.Null(disconnected.MonitoredEndpointId);
        Assert.Empty(disconnected.Sessions);
        Assert.Equal(0.8f, engine.Sessions[local.Key].Volume);

        engine.Devices = [new("speakers", "Speakers", true), new("usb", "USB headset", false)];
        engine.Sessions.Add(remote.Key, remote);
        var reconnected = await mixer.RefreshAsync();
        Assert.Equal("usb", reconnected.MonitoredEndpointId);
        Assert.Equal(remote.Key, Assert.Single(reconnected.Sessions).Session.Key);
        Assert.Equal(0.4f, engine.Sessions[remote.Key].Volume);
        Assert.Equal(0.8f, engine.Sessions[local.Key].Volume);

        engine.Devices = [new("speakers", "Speakers", true)];
        engine.Sessions.Remove(remote.Key);
        Assert.Null((await mixer.RefreshAsync()).MonitoredEndpointId);
        Assert.Equal(0.8f, engine.Sessions[local.Key].Volume);

        engine.Devices = [new("speakers", "Speakers", true), new("usb", "USB headset", false)];
        engine.Sessions.Add(remote.Key, remote);
        Assert.Equal("usb", (await mixer.RefreshAsync()).MonitoredEndpointId);

        var following = await mixer.SelectPlaybackEndpointAsync(PlaybackSelection.FollowDefault);
        Assert.Equal("speakers", following.MonitoredEndpointId);
        Assert.Equal(0.8f, engine.Sessions[remote.Key].Volume);
    }

    [Fact]
    public async Task CommunicationsDefaultAloneDoesNotEstablishAMonitoredEndpoint()
    {
        var session = CreateSession("discord", "one", 0.8f);
        var engine = new FakeEngine(session)
        {
            Devices = [new("speakers", "Speakers", false) { IsDefaultCommunications = true, MasterMuted = true }]
        };
        using var mixer = new AudioMixer(engine, new SessionClassification(new NoOverrides()),
            PlaybackSelection.FollowDefault);
        var snapshot = await mixer.SetBalanceAsync(new MixLevel(1f));

        Assert.Null(snapshot.MonitoredEndpointId);
        Assert.Empty(snapshot.Sessions);
        Assert.Equal(0, engine.VolumeWrites);
        Assert.Equal(0, engine.MuteWrites);
    }

    [Fact]
    public async Task MovingBalanceAcrossItsRangeRepeatedlyDoesNotDriftAnyBaseVolume()
    {
        var game = CreateSession("cs2", "game-1", 0.83f);
        var anotherGame = CreateSession("CS2.exe", "game-2", 0.83f, endpoint: "headphones");
        var chat = CreateSession("discord", "chat", 0.67f);
        var media = CreateSession("chrome", "media", 0.91f);
        var engine = new FakeEngine(game, anotherGame, chat, media);
        using var mixer = CreateMixer(engine);
        await mixer.SetCategoryAsync(ApplicationCategory.Game, new MixLevel(0.7f));
        await mixer.SetCategoryAsync(ApplicationCategory.Chat, new MixLevel(0.6f));

        for (var cycle = 0; cycle < 30; cycle++)
        {
            foreach (var position in new[] { 0f, 0.19f, 0.5f, 0.81f, 1f, 0.5f })
            {
                var snapshot = await mixer.SetBalanceAsync(new MixLevel(position));
                Assert.All(snapshot.Sessions.Where(item => item.Category == ApplicationCategory.Game),
                    item => Assert.Equal(0.83f, item.Application.Volume.Value));
                Assert.Equal(0.67f, snapshot.Sessions.Single(item => item.Category == ApplicationCategory.Chat).Application.Volume.Value);
                Assert.Equal(0.91f, engine.Sessions[media.Key].Volume);
            }
        }

        Assert.Equal(0.83f * 0.7f, engine.Sessions[game.Key].Volume);
        Assert.Equal(engine.Sessions[game.Key].Volume, engine.Sessions[anotherGame.Key].Volume);
        Assert.Equal(0.67f * 0.6f, engine.Sessions[chat.Key].Volume);
    }

    [Fact]
    public async Task ZeroBalanceWritesExactZeroAndRestoresAQuietBase()
    {
        var session = CreateSession("cs2", "quiet", 0.0001f);
        var engine = new FakeEngine(session);
        using var mixer = CreateMixer(engine);

        await mixer.SetBalanceAsync(new MixLevel(0f));
        Assert.Equal(0f, engine.Sessions[session.Key].Volume);
        await mixer.SetBalanceAsync(MixLevel.Center);
        Assert.Equal(session.Volume, engine.Sessions[session.Key].Volume);
    }

    [Fact]
    public async Task RestartedApplicationUsesRememberedBaseOnNewDeviceWithoutApplyingDeviceMaster()
    {
        var original = CreateSession("cs2", "old", 0.8f);
        var engine = new FakeEngine(original)
        {
            Devices = [new PlaybackDevice("headphones", "Headphones", true) { MasterVolume = 0.15f }]
        };
        using var mixer = CreateMixer(engine);
        await mixer.SetBalanceAsync(new MixLevel(0.25f));
        await mixer.SetApplicationAsync(MixApplicationId.FromSession(original), muted: true);
        engine.Sessions.Clear();
        await mixer.RefreshAsync();

        var restarted = CreateSession("CS2.EXE", "new", 0.14f, endpoint: "headphones") with { ProcessId = 55 };
        engine.Sessions.Add(restarted.Key, restarted);
        var snapshot = await mixer.RefreshAsync();

        Assert.Equal(0.15f, Assert.Single(snapshot.Devices).MasterVolume);
        Assert.Equal(0.8f, Assert.Single(snapshot.Sessions).Application.Volume.Value);
        Assert.Equal(0.4f, engine.Sessions[restarted.Key].Volume);
        Assert.True(engine.Sessions[restarted.Key].IsMuted);
    }

    [Fact]
    public async Task ReassignmentUsesNewCategoryWithoutRebasingPreviouslyAttenuatedSession()
    {
        var original = CreateSession("cs2", "game", 0.8f);
        var engine = new FakeEngine(original);
        var preferences = new MutableOverrides();
        using var mixer = new AudioMixer(engine, new SessionClassification(preferences));
        await mixer.SetCategoryAsync(ApplicationCategory.Chat, new MixLevel(0.5f), muted: true);
        await mixer.SetBalanceAsync(new MixLevel(0.25f));

        await preferences.SetOverrideAsync("cs2", ApplicationCategory.Chat);
        var reassigned = Assert.Single((await mixer.RefreshAsync()).Sessions);

        Assert.Equal(ApplicationCategory.Chat, reassigned.Category);
        Assert.Equal(0.8f, reassigned.Application.Volume.Value);
        Assert.False(reassigned.Application.IsMuted);
        Assert.Equal(0.4f, reassigned.Effective.Volume.Value);
        Assert.True(engine.Sessions[original.Key].IsMuted);
        await mixer.SetCategoryAsync(ApplicationCategory.Chat, muted: false);
        Assert.False(engine.Sessions[original.Key].IsMuted);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ExternalSliderEditsWhileAtZeroAreAbsoluteBaseValues(bool categoryAtZero)
    {
        var session = CreateSession("discord", "chat", categoryAtZero ? 0.8f : 0f);
        var engine = new FakeEngine(session);
        using var mixer = CreateMixer(engine);
        await mixer.SetCategoryAsync(ApplicationCategory.Chat, categoryAtZero ? new MixLevel(0f) : MixLevel.Full);
        var appId = MixApplicationId.FromSession(session);
        await mixer.SetApplicationAsync(appId, muted: true);
        Assert.Equal(0f, engine.Sessions[session.Key].Volume);

        engine.ExternalVolume(session.Key, 0.6f);
        var edited = Assert.Single((await mixer.RefreshAsync()).Sessions);

        Assert.Equal(0.6f, edited.Application.Volume.Value);
        Assert.True(edited.Application.IsMuted);
        Assert.Equal(categoryAtZero ? 0f : 0.6f, edited.Effective.Volume.Value);
        await mixer.SetCategoryAsync(ApplicationCategory.Chat, MixLevel.Full);
        await mixer.SetApplicationAsync(appId, muted: false);
        Assert.Equal(0.6f, engine.Sessions[session.Key].Volume);
        Assert.False(engine.Sessions[session.Key].IsMuted);
    }

    [Fact]
    public void MixerHostAllowsOnlyOneLiveOwnerAndReopensAfterRelease()
    {
        var name = $"AudioMix.Tests.{Guid.NewGuid():N}";
        using (var first = MixerHost.TryAcquire(name))
        {
            Assert.NotNull(first);
            Assert.Null(MixerHost.TryAcquire(name));
        }
        using var replacement = MixerHost.TryAcquire(name);
        Assert.NotNull(replacement);
    }

    [Theory]
    [InlineData(false, ApplicationCategory.Media)]
    [InlineData(true, ApplicationCategory.Chat)]
    public async Task InvalidPreferencesDoNotInterruptMixingOrRestoration(
        bool previouslyLoaded, ApplicationCategory expected)
    {
        var directory = Directory.CreateTempSubdirectory("audiomix-audit-");
        try
        {
            var path = Path.Combine(directory.FullName, "overrides.json");
            var preferences = new JsonClassificationPreferences(path);
            var session = CreateSession("chrome.exe", "browser", 0.8f);
            var engine = new FakeEngine(session);
            using var mixer = new AudioMixer(engine, new SessionClassification(preferences));

            if (previouslyLoaded)
            {
                await preferences.SetOverrideAsync("Chrome.exe", ApplicationCategory.Chat);
                await mixer.RefreshAsync();
            }
            await File.WriteAllTextAsync(path, "{");

            var changed = await mixer.SetCategoryAsync(expected, new MixLevel(0.5f));
            Assert.Equal(expected, Assert.Single(changed.Sessions).Category);
            Assert.Contains("Classification preferences could not be read", Assert.Single(changed.Errors));
            Assert.Equal(0.4f, engine.Sessions[session.Key].Volume);

            await mixer.RestoreApplicationLevelsAsync();
            Assert.Equal(0.8f, engine.Sessions[session.Key].Volume);
            Assert.Equal("{", await File.ReadAllTextAsync(path));

            await File.WriteAllTextAsync(path, """{"chrome.exe":"Other"}""");
            var recovered = await mixer.RefreshAsync();
            Assert.Empty(recovered.Errors);
            Assert.Equal(ApplicationCategory.Other, Assert.Single(recovered.Sessions).Category);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task SnapshotKeepsDeviceAndCategoryStateWithoutActiveSessions()
    {
        var engine = new FakeEngine
        {
            Devices = [new PlaybackDevice("speakers", "Speakers", true)]
        };
        using var mixer = CreateMixer(engine);

        var mixed = await mixer.SetCategoryAsync(ApplicationCategory.Game, new MixLevel(0.35f), true);

        Assert.Empty(mixed.Sessions);
        Assert.True(Assert.Single(mixed.Devices).IsDefault);
        Assert.Equal(new MixControls(new MixLevel(0.35f), true), mixed.Categories[ApplicationCategory.Game]);
        await mixer.SetCategoryAsync(ApplicationCategory.Game, muted: false);
        Assert.True(mixed.Categories[ApplicationCategory.Game].IsMuted);
    }

    [Fact]
    public async Task RepeatedRefreshAndSettingCommandsNeverCompoundAttenuation()
    {
        var session = CreateSession("cs2.exe", "game", 0.8f);
        var engine = new FakeEngine(session);
        using var mixer = CreateMixer(engine);

        await mixer.SetCategoryAsync(ApplicationCategory.Game, new MixLevel(0.5f));
        var mixed = await mixer.SetBalanceAsync(new MixLevel(0.25f));
        Assert.Equal(0.2f, Assert.Single(mixed.Sessions).Effective.Volume.Value);
        var writes = engine.VolumeWrites;

        for (var index = 0; index < 10; index++)
        {
            await mixer.SetBalanceAsync(new MixLevel(0.25f));
            var current = Assert.Single((await mixer.RefreshAsync()).Sessions);
            Assert.Equal(0.8f, current.Application.Volume.Value);
            Assert.Equal(0.2f, current.Effective.Volume.Value);
        }

        Assert.Equal(writes, engine.VolumeWrites);
        await mixer.RestoreApplicationLevelsAsync();
        Assert.Equal(0.8f, engine.Sessions[session.Key].Volume);
    }

    [Fact]
    public async Task AppControlsApplyAcrossSessionsAndNewSessionsInheritTheBase()
    {
        var first = CreateSession("Discord.exe", "first", 0.8f);
        var second = CreateSession("DISCORD.EXE", "second", 0.3f, endpoint: "headphones");
        var engine = new FakeEngine(first);
        using var mixer = CreateMixer(engine);
        await mixer.RefreshAsync();
        await mixer.SetApplicationAsync(MixApplicationId.FromSession(first), new MixLevel(0.6f), true);
        await mixer.SetBalanceAsync(new MixLevel(0.75f));
        engine.Sessions.Add(second.Key, second);

        var snapshot = await mixer.RefreshAsync();

        Assert.Equal(2, snapshot.Sessions.Count);
        Assert.All(snapshot.Sessions, item =>
        {
            Assert.Equal(0.6f, item.Application.Volume.Value);
            Assert.Equal(0.3f, engine.Sessions[item.Session.Key].Volume);
            Assert.True(engine.Sessions[item.Session.Key].IsMuted);
        });
    }

    [Fact]
    public async Task CategoryUnmutePreservesApplicationMuteAndVolume()
    {
        var muted = CreateSession("discord.exe", "first", 0.8f, muted: true);
        var audible = CreateSession("teams.exe", "second", 0.5f);
        var engine = new FakeEngine(muted, audible);
        using var mixer = CreateMixer(engine);
        await mixer.SetCategoryAsync(ApplicationCategory.Chat, muted: true);
        Assert.Equal(1, engine.MuteWrites);
        Assert.All(engine.Sessions.Values, item => Assert.True(item.IsMuted));

        await mixer.SetCategoryAsync(ApplicationCategory.Chat, muted: false);

        Assert.True(engine.Sessions[muted.Key].IsMuted);
        Assert.False(engine.Sessions[audible.Key].IsMuted);
        Assert.Equal(0, engine.VolumeWrites);
    }

    [Fact]
    public async Task ExternalVolumeAndMuteEditsAreAppliedOnlyOnceAndRemainIndependent()
    {
        var first = CreateSession("Discord.exe", "first", 0.8f);
        var second = CreateSession("discord.exe", "second", 0.8f);
        var engine = new FakeEngine(first, second);
        using var mixer = CreateMixer(engine);
        await mixer.SetCategoryAsync(ApplicationCategory.Chat, new MixLevel(0.5f), muted: true);
        engine.ExternalVolume(first.Key, 0.6f);

        var updated = await mixer.RefreshAsync();
        Assert.All(updated.Sessions, item =>
        {
            Assert.Equal(0.6f, item.Application.Volume.Value);
            Assert.False(item.Application.IsMuted);
            Assert.Equal(0.3f, item.Effective.Volume.Value);
            Assert.True(item.Effective.IsMuted);
        });
        var writes = engine.VolumeWrites;
        await mixer.RefreshAsync();
        Assert.Equal(writes, engine.VolumeWrites);

        engine.ExternalMute(second.Key, false);
        await mixer.RefreshAsync();
        Assert.True(engine.Sessions[second.Key].IsMuted);
        await mixer.SetCategoryAsync(ApplicationCategory.Chat, muted: false);
        Assert.All(engine.Sessions.Values, item => Assert.False(item.IsMuted));
        Assert.Equal(writes, engine.VolumeWrites);
    }

    [Fact]
    public async Task LatestExternalEditAcrossSessionsWinsAndOldEditsCannotOverwriteExplicitChanges()
    {
        var first = CreateSession("cs2.exe", "first", 1f);
        var second = CreateSession("CS2.EXE", "second", 1f);
        var engine = new FakeEngine(first, second);
        using var mixer = CreateMixer(engine);
        await mixer.RefreshAsync();

        engine.ExternalVolume(second.Key, 0.3f);
        engine.ExternalVolume(first.Key, 0.6f);
        var updated = await mixer.RefreshAsync();
        Assert.All(updated.Sessions, item => Assert.Equal(0.6f, item.Application.Volume.Value));

        await mixer.SetApplicationAsync(MixApplicationId.FromSession(first), new MixLevel(0.7f));
        Assert.All((await mixer.RefreshAsync()).Sessions,
            item => Assert.Equal(0.7f, item.Application.Volume.Value));
    }

    [Fact]
    public async Task ExternalVolumeAtZeroGainIsRetainedWhenChatMixReturnsToCenter()
    {
        var session = CreateSession("cs2.exe", "game", 0.8f);
        var engine = new FakeEngine(session);
        using var mixer = CreateMixer(engine);
        await mixer.SetBalanceAsync(new MixLevel(0));
        Assert.Equal(0, engine.Sessions[session.Key].Volume);

        engine.ExternalVolume(session.Key, 0.6f);
        await mixer.RefreshAsync();
        Assert.Equal(0, engine.Sessions[session.Key].Volume);
        await mixer.SetBalanceAsync(MixLevel.Center);
        Assert.Equal(0.6f, engine.Sessions[session.Key].Volume);
    }

    [Fact]
    public async Task DisconnectedSessionDoesNotPreventOtherWritesOrResetApplicationBase()
    {
        var first = CreateSession("cs2.exe", "first", 0.8f);
        var second = CreateSession("discord.exe", "second", 0.5f);
        var engine = new FakeEngine(first, second);
        using var mixer = CreateMixer(engine);
        await mixer.RefreshAsync();
        engine.DisconnectOnWrite = first.Key;
        await mixer.SetCategoryAsync(ApplicationCategory.Game, new MixLevel(0.5f));
        await mixer.SetCategoryAsync(ApplicationCategory.Chat, new MixLevel(0.5f));
        Assert.Equal(0.25f, engine.Sessions[second.Key].Volume);

        var replacement = CreateSession("cs2.exe", "replacement", 0.1f);
        engine.Sessions.Add(replacement.Key, replacement);
        await mixer.RefreshAsync();
        Assert.Equal(0.4f, engine.Sessions[replacement.Key].Volume);
    }

    [Fact]
    public async Task UnidentifiedSessionsDoNotShareApplicationControls()
    {
        var first = CreateSession(null, "first", 0.8f);
        var second = CreateSession(null, "second", 0.5f);
        var engine = new FakeEngine(first, second);
        using var mixer = CreateMixer(engine);
        await mixer.RefreshAsync();

        await mixer.SetApplicationAsync(MixApplicationId.FromSession(first), muted: true);

        Assert.True(engine.Sessions[first.Key].IsMuted);
        Assert.False(engine.Sessions[second.Key].IsMuted);
        Assert.Equal(0.5f, engine.Sessions[second.Key].Volume);
    }

    [Fact]
    public async Task RunLoopProcessesExternalEditsAndStopsOnCancellation()
    {
        var session = CreateSession("cs2.exe", "game", 0.8f);
        var engine = new FakeEngine(session);
        using var mixer = CreateMixer(engine);
        await mixer.SetCategoryAsync(ApplicationCategory.Game, new MixLevel(0.5f));
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var monitor = mixer.RunAsync(stop.Token);
        try
        {
            engine.ExternalVolume(session.Key, 0.6f);
            float written;
            do
            {
                written = await engine.WrittenVolumes.Reader.ReadAsync(stop.Token);
            }
            while (written != 0.3f);
        }
        finally
        {
            stop.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => monitor);
        }
    }

    private static AudioMixer CreateMixer(FakeEngine engine) => new(engine, new SessionClassification(new NoOverrides()));

    private static PlaybackSession CreateSession(string? executable, string instance, float volume,
        bool muted = false, string endpoint = "speakers") =>
        new(new SessionKey(endpoint, instance), 1, executable, false, SessionState.Active, volume, muted);

    private sealed class FakeEngine(params PlaybackSession[] sessions) : IAudioEngine
    {
        private readonly Channel<bool> changes = Channel.CreateBounded<bool>(1);
        private readonly object sync = new();
        private long revision;

        public Dictionary<SessionKey, PlaybackSession> Sessions { get; } = sessions.ToDictionary(s => s.Key);
        public IReadOnlyList<PlaybackDevice> Devices { get; set; } = [];
        public Channel<float> WrittenVolumes { get; } = Channel.CreateUnbounded<float>();
        public ChannelReader<bool> Changes => changes.Reader;
        public int VolumeWrites { get; private set; }
        public int MuteWrites { get; private set; }
        public SessionKey? DisconnectOnWrite { get; set; }

        public Task<AudioSnapshot> GetSnapshotAsync()
        {
            lock (sync)
                return Task.FromResult(new AudioSnapshot(Devices, Sessions.Values.ToArray(), []));
        }

        public Task SetVolumeAsync(SessionKey key, SessionVolume volume)
        {
            lock (sync)
            {
                ThrowIfDisconnected(key);
                Sessions[key] = Sessions[key] with { Volume = volume.Value };
                VolumeWrites++;
                WrittenVolumes.Writer.TryWrite(volume.Value);
                changes.Writer.TryWrite(true);
            }
            return Task.CompletedTask;
        }

        public Task SetMuteAsync(SessionKey key, bool muted)
        {
            lock (sync)
            {
                ThrowIfDisconnected(key);
                Sessions[key] = Sessions[key] with { IsMuted = muted };
                MuteWrites++;
                changes.Writer.TryWrite(true);
            }
            return Task.CompletedTask;
        }

        public void ExternalVolume(SessionKey key, float value)
        {
            lock (sync)
            {
                Sessions[key] = Sessions[key] with { Volume = value, ExternalVolume = new(++revision, value) };
                changes.Writer.TryWrite(true);
            }
        }

        public void ExternalMute(SessionKey key, bool value)
        {
            lock (sync)
            {
                Sessions[key] = Sessions[key] with { IsMuted = value, ExternalMute = new(++revision, value) };
                changes.Writer.TryWrite(true);
            }
        }

        private void ThrowIfDisconnected(SessionKey key)
        {
            if (DisconnectOnWrite == key)
            {
                Sessions.Remove(key);
                throw new AudioSessionUnavailableException("Test session disconnected.");
            }
        }
    }

    private sealed class NoOverrides : IClassificationPreferences
    {
        public Task<IReadOnlyDictionary<string, ApplicationCategory>> LoadAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<string, ApplicationCategory>>(
                new Dictionary<string, ApplicationCategory>());

        public Task SetOverrideAsync(string executableName, ApplicationCategory? category,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class MutableOverrides : IClassificationPreferences
    {
        private readonly Dictionary<string, ApplicationCategory> rules = [];

        public Task<IReadOnlyDictionary<string, ApplicationCategory>> LoadAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyDictionary<string, ApplicationCategory>>(rules);

        public Task SetOverrideAsync(string executableName, ApplicationCategory? category,
            CancellationToken cancellationToken = default)
        {
            if (category is { } value)
                rules[executableName] = value;
            else
                rules.Remove(executableName);
            return Task.CompletedTask;
        }
    }
}
