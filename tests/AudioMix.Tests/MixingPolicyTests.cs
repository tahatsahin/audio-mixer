using AudioMix.Core;
using Xunit;

namespace AudioMix.Tests;

public sealed class MixingPolicyTests
{
    [Theory]
    [InlineData(0f, 0f, 1f)]
    [InlineData(0.125f, 0.25f, 1f)]
    [InlineData(0.25f, 0.5f, 1f)]
    [InlineData(0.5f, 1f, 1f)]
    [InlineData(0.625f, 1f, 0.75f)]
    [InlineData(0.75f, 1f, 0.5f)]
    [InlineData(1f, 1f, 0f)]
    public void ChatMixAttenuatesOnlyOneSide(float balance, float game, float chat)
    {
        Assert.Equal(game, MixingPolicy.Calculate(MixControls.Default, MixControls.Default,
            ApplicationCategory.Game, new(balance)).Volume.Value);
        Assert.Equal(chat, MixingPolicy.Calculate(MixControls.Default, MixControls.Default,
            ApplicationCategory.Chat, new(balance)).Volume.Value);
    }

    [Theory]
    [InlineData(ApplicationCategory.Media, 0f)]
    [InlineData(ApplicationCategory.Media, 1f)]
    [InlineData(ApplicationCategory.System, 0f)]
    [InlineData(ApplicationCategory.System, 1f)]
    [InlineData(ApplicationCategory.Other, 0f)]
    [InlineData(ApplicationCategory.Other, 1f)]
    public void OtherCategoriesIgnoreChatMix(ApplicationCategory category, float balance) =>
        Assert.Equal(0.125f, MixingPolicy.Calculate(new(new(0.5f), false),
            new(new(0.25f), false), category, new(balance)).Volume.Value);

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void MuteFlagsCombineIndependentlyOfVolume(bool applicationMute, bool categoryMute)
    {
        var result = MixingPolicy.Calculate(new(new(0.5f), applicationMute),
            new(new(0.5f), categoryMute), ApplicationCategory.Game, new(0.25f));

        Assert.Equal(applicationMute || categoryMute, result.IsMuted);
        Assert.Equal(0.125f, result.Volume.Value);
    }

    [Theory]
    [InlineData(0f, 1f, 0f)]
    [InlineData(1f, 0f, 0f)]
    [InlineData(1f, 1f, 1f)]
    public void VolumeBoundariesDoNotToggleMute(float app, float category, float result)
    {
        var mix = MixingPolicy.Calculate(new(new(app), false), new(new(category), false),
            ApplicationCategory.Other, MixLevel.Center);

        Assert.Equal(result, mix.Volume.Value);
        Assert.False(mix.IsMuted);
    }

    [Theory]
    [InlineData(-0.001f)]
    [InlineData(1.001f)]
    [InlineData(float.NaN)]
    [InlineData(float.NegativeInfinity)]
    [InlineData(float.PositiveInfinity)]
    public void MixLevelsRejectInvalidInputs(float invalid) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new MixLevel(invalid));
}
