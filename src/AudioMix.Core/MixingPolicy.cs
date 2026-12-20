namespace AudioMix.Core;

public readonly record struct MixLevel
{
    public float Value { get; }

    public MixLevel(float value)
    {
        if (!float.IsFinite(value) || value is < 0 or > 1)
            throw new ArgumentOutOfRangeException(nameof(value), "Mix levels must be between 0 and 1.");
        Value = value;
    }

    public static MixLevel Full => new(1f);
    public static MixLevel Center => new(0.5f);
}

public readonly record struct MixControls(MixLevel Volume, bool IsMuted)
{
    public static MixControls Default => new(MixLevel.Full, false);
}

public static class MixingPolicy
{
    private static float GetGain(ApplicationCategory category, MixLevel categoryVolume, MixLevel balance)
    {
        var balanceGain = category switch
        {
            ApplicationCategory.Game => Math.Min(1f, 2f * balance.Value),
            ApplicationCategory.Chat => Math.Min(1f, 2f * (1f - balance.Value)),
            _ => 1f
        };
        return categoryVolume.Value * balanceGain;
    }

    public static MixControls Calculate(MixControls application, MixControls category,
        ApplicationCategory classification, MixLevel balance) =>
        new(new MixLevel(application.Volume.Value * GetGain(classification, category.Volume, balance)),
            application.IsMuted || category.IsMuted);

}
