namespace AudioMix.Application;

/// <summary>A normalized Windows session volume scalar.</summary>
public readonly record struct SessionVolume
{
    public float Value { get; }

    public SessionVolume(float value)
    {
        if (!float.IsFinite(value) || value < 0 || value > 1)
            throw new ArgumentOutOfRangeException(nameof(value), "Volume must be between 0 and 1.");
        Value = value;
    }
}
