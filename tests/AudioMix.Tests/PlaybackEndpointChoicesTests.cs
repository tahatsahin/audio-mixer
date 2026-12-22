using AudioMix.Application;
using Xunit;

namespace AudioMix.Tests;

public sealed class PlaybackEndpointChoicesTests
{
    [Theory]
    [InlineData("Disabled")]
    [InlineData("Unplugged")]
    [InlineData("NotPresent")]
    [InlineData(null)]
    public void ExcludesUnavailableEndpointsEvenIfTheyHaveDefaultRoles(string? state)
    {
        var unavailable = new PlaybackDevice("offline", "Offline", true)
        {
            IsAvailable = false,
            IsDefaultCommunications = true,
            NativeState = state
        };
        var active = new PlaybackDevice("active", "Speakers", false);

        Assert.Equal(active, Assert.Single(PlaybackEndpointChoices.Available([unavailable, active])));
    }

    [Fact]
    public void DeduplicatesIdsAndKeepsDistinctEndpointsWithTheSameName()
    {
        var speaker = new PlaybackDevice("one", "Speakers", true)
        {
            IsDefaultConsole = true,
            IsDefaultCommunications = true
        };
        var secondSpeaker = speaker with { Id = "two" };

        Assert.Equal([speaker, secondSpeaker], PlaybackEndpointChoices.Available([speaker, speaker, secondSpeaker]));
    }

    [Fact]
    public void RemovedChoiceReturnsOnceWhenItsStableIdReconnects()
    {
        var preferred = new PlaybackDevice("preferred", "Headset", false);
        var other = new PlaybackDevice("other", "Monitor", true);
        var disconnected = preferred with { IsAvailable = false };

        Assert.Equal([preferred, other], PlaybackEndpointChoices.Available([preferred, other]));
        Assert.Equal(other, Assert.Single(PlaybackEndpointChoices.Available([disconnected, other])));
        Assert.Equal(other, Assert.Single(PlaybackEndpointChoices.Available([other])));
        Assert.Equal([other, preferred], PlaybackEndpointChoices.Available([other, disconnected, preferred, preferred]));
    }
}
