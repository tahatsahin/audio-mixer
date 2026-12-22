using AudioMix.Application;
using AudioMix.Core;
using Xunit;

namespace AudioMix.Tests;

public sealed class ActivityMeterTests
{
    [Fact]
    public void UsesMaximumSupportedSessionPeakForApplicationAndCategory()
    {
        var soft = Session("chrome.exe", "one", ApplicationCategory.Media);
        var loud = Session("CHROME.EXE", "two", ApplicationCategory.Media);
        var otherApp = Session("vlc.exe", "three", ApplicationCategory.Media);
        var chat = Session("Discord.exe", "four", ApplicationCategory.Chat);
        var meters = new ActivityMeters();

        var frame = meters.Update([soft, loud, otherApp, chat], new Dictionary<SessionKey, float>()
        {
            [soft.Session.Key] = 0.2f,
            [loud.Session.Key] = 0.65f,
            [otherApp.Session.Key] = 0.7f,
            [chat.Session.Key] = 0f
        }, TimeSpan.Zero);

        Assert.Equal(0.65f, frame.Sessions[loud.Session.Key].Peak);
        Assert.Equal(0.65f, frame.Applications[soft.ApplicationId].Peak);
        Assert.Equal(0.7f, frame.Categories[ApplicationCategory.Media].Peak);
        Assert.Equal(AudioActivity.Active, frame.Categories[ApplicationCategory.Media].Activity);
        Assert.Equal(AudioActivity.Silent, frame.Categories[ApplicationCategory.Chat].Activity);
    }

    [Fact]
    public void DecaysByElapsedTimeAndRecoversImmediatelyOnNewActivity()
    {
        var session = Session("chrome", "one", ApplicationCategory.Media);
        var meters = new ActivityMeters();
        Dictionary<SessionKey, float> samples = new() { [session.Session.Key] = 1f };
        meters.Update([session], samples, TimeSpan.Zero);

        samples[session.Session.Key] = 0;
        var fading = meters.Update([session], samples, TimeSpan.FromMilliseconds(100));
        Assert.Equal(0f, fading.Applications[session.ApplicationId].Peak);
        Assert.Equal(0.75f, fading.Applications[session.ApplicationId].DisplayPeak);

        var quiet = meters.Update([session], samples, TimeSpan.FromMilliseconds(300));
        Assert.Equal(AudioActivity.Silent, quiet.Applications[session.ApplicationId].Activity);
        samples[session.Session.Key] = 0.9f;
        Assert.Equal(0.9f, meters.Update([session], samples, TimeSpan.Zero)
            .Applications[session.ApplicationId].DisplayPeak);
    }

    [Fact]
    public void DisconnectedOrUnsupportedSessionsDoNotLeaveStaleActivity()
    {
        var session = Session("chrome", "one", ApplicationCategory.Media);
        var meters = new ActivityMeters();
        Dictionary<SessionKey, float> samples = new() { [session.Session.Key] = 1f };
        meters.Update([session], samples, TimeSpan.Zero);

        var disconnected = meters.Update([], samples, TimeSpan.Zero);
        Assert.Empty(disconnected.Sessions);
        Assert.Empty(disconnected.Applications);
        Assert.Empty(disconnected.Categories);
        var unsupported = meters.Update([session], new Dictionary<SessionKey, float>
        {
            [session.Session.Key] = float.NaN
        }, TimeSpan.Zero);
        Assert.Empty(unsupported.Sessions);
        Assert.Equal(AudioActivity.Unavailable, unsupported.Applications.GetValueOrDefault(session.ApplicationId).Activity);

        samples[session.Session.Key] = 0;
        Assert.Equal(AudioActivity.Silent, meters.Update([session], samples, TimeSpan.Zero)
            .Applications[session.ApplicationId].Activity);
    }

    [Fact]
    public void ClampsFiniteSamplesAndIgnoresUnmatchedSessions()
    {
        var session = Session("chrome", "one", ApplicationCategory.Media);
        var meters = new ActivityMeters();
        var frame = meters.Update([session], new Dictionary<SessionKey, float>
        {
            [session.Session.Key] = 1.2f,
            [new SessionKey("removed", "other")] = 0.9f
        }, TimeSpan.Zero);

        Assert.Equal(1f, Assert.Single(frame.Sessions).Value.Peak);
        Assert.Empty(meters.Update([session], new Dictionary<SessionKey, float>(), TimeSpan.Zero).Sessions);
    }

    [Fact]
    public async Task HidingDropsInFlightResultAndPreventsSamplingUntilVisible()
    {
        var session = Session("chrome", "one", ApplicationCategory.Media);
        var source = new FakeMeterSource();
        var sampler = new MeterSampler(source);

        Assert.Null(await sampler.SampleAsync(() => [session]));
        Assert.Equal(0, source.Calls);
        sampler.SetVisible(true);
        var pending = sampler.SampleAsync(() => [session], "first");
        Assert.Equal("first", source.LastEndpoint);
        Assert.Null(await sampler.SampleAsync(() => [session]));
        sampler.SetVisible(false);
        source.Next.SetResult(new Dictionary<SessionKey, float> { [session.Session.Key] = 1f });
        Assert.Null(await pending);
        Assert.Null(await sampler.SampleAsync(() => [session]));
        Assert.Equal(1, source.Calls);

        sampler.SetVisible(true);
        source.Next = new();
        var resumed = sampler.SampleAsync(() => [session], "second");
        Assert.Equal("second", source.LastEndpoint);
        source.Next.SetResult(new Dictionary<SessionKey, float> { [session.Session.Key] = 0f });
        Assert.Equal(AudioActivity.Silent, (await resumed)!.Applications[session.ApplicationId].Activity);
        Assert.Equal(2, source.Calls);
    }

    private static MixedSession Session(string executable, string instance, ApplicationCategory category)
    {
        var session = new PlaybackSession(new SessionKey("test", instance), 1, executable, false, SessionState.Active, 1, false);
        return new(session, MixApplicationId.FromSession(session), category, MixControls.Default,
            MixControls.Default, MixControls.Default);
    }

    [Fact]
    public async Task ReopeningOnAnotherEndpointDiscardsTheOldInFlightFrame()
    {
        var source = new FakeMeterSource();
        var sampler = new MeterSampler(source);
        var session = Session("chrome", "one", ApplicationCategory.Media);
        sampler.SetVisible(true);
        var old = sampler.SampleAsync(() => [session], "first");
        sampler.SetVisible(false);
        sampler.SetVisible(true);
        Assert.Null(await sampler.SampleAsync(() => [session], "second"));
        source.Next.SetResult(new Dictionary<SessionKey, float> { [session.Session.Key] = 1f });
        Assert.Null(await old);

        source.Next = new();
        var fresh = sampler.SampleAsync(() => [session], "second");
        source.Next.SetResult(new Dictionary<SessionKey, float> { [session.Session.Key] = 0f });
        Assert.Equal(AudioActivity.Silent, (await fresh)!.Sessions[session.Session.Key].Activity);
        Assert.Equal("second", source.LastEndpoint);
    }

    private sealed class FakeMeterSource : IAudioMeterSource
    {
        public int Calls { get; private set; }
        public TaskCompletionSource<IReadOnlyDictionary<SessionKey, float>> Next { get; set; } = new();

        public string? LastEndpoint { get; private set; }

        public Task<IReadOnlyDictionary<SessionKey, float>> ReadPeaksAsync(string? endpointId = null)
        {
            LastEndpoint = endpointId;
            Calls++;
            return Next.Task;
        }
    }
}
