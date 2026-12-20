using AudioMix.Application;
using Xunit;

namespace AudioMix.Tests;

public sealed class SessionVolumeTests
{
    [Theory]
    [InlineData(0f)]
    [InlineData(0.35f)]
    [InlineData(1f)]
    public void PreservesValidScalars(float value) =>
        Assert.Equal(value, new SessionVolume(value).Value);

    [Theory]
    [InlineData(-0.01f)]
    [InlineData(1.01f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    public void RejectsInvalidScalars(float value) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new SessionVolume(value));
}
