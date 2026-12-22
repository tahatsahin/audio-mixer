using AudioMix.Core;

namespace AudioMix.Application;

public interface IAudioMeterSource
{
    Task<IReadOnlyDictionary<SessionKey, float>> ReadPeaksAsync(string? endpointId = null);
}

public enum AudioActivity { Unavailable, Silent, Active }

public readonly record struct MeterReading(float Peak, float DisplayPeak, AudioActivity Activity);

public sealed record MeterFrame(
    IReadOnlyDictionary<SessionKey, MeterReading> Sessions,
    IReadOnlyDictionary<MixApplicationId, MeterReading> Applications,
    IReadOnlyDictionary<ApplicationCategory, MeterReading> Categories);

public sealed class ActivityMeters
{
    private const float ActivityThreshold = 0.003f;
    private const float DecayPerSecond = 2.5f;
    private MeterFrame? previous;

    public MeterFrame Update(IReadOnlyList<MixedSession> topology,
        IReadOnlyDictionary<SessionKey, float> samples, TimeSpan elapsed)
    {
        var sessionPeaks = new Dictionary<SessionKey, float>();
        var appPeaks = new Dictionary<MixApplicationId, float>();
        var categoryPeaks = new Dictionary<ApplicationCategory, float>();

        foreach (var member in topology)
        {
            if (!samples.TryGetValue(member.Session.Key, out var sample) || !float.IsFinite(sample))
                continue;

            var peak = Math.Clamp(sample, 0f, 1f);
            sessionPeaks[member.Session.Key] = peak;
            appPeaks[member.ApplicationId] = Math.Max(peak, appPeaks.GetValueOrDefault(member.ApplicationId));
            categoryPeaks[member.Category] = Math.Max(peak, categoryPeaks.GetValueOrDefault(member.Category));
        }

        var drop = (float)Math.Max(0, elapsed.TotalSeconds) * DecayPerSecond;
        previous = new MeterFrame(Smooth(sessionPeaks, previous?.Sessions, drop),
            Smooth(appPeaks, previous?.Applications, drop), Smooth(categoryPeaks, previous?.Categories, drop));
        return previous;
    }

    public void Reset() => previous = null;

    private static Dictionary<TKey, MeterReading> Smooth<TKey>(Dictionary<TKey, float> peaks,
        IReadOnlyDictionary<TKey, MeterReading>? previous, float drop) where TKey : notnull
    {
        var result = new Dictionary<TKey, MeterReading>(peaks.Count);
        foreach (var (key, peak) in peaks)
        {
            var display = Math.Max(peak, (previous?.GetValueOrDefault(key).DisplayPeak ?? 0f) - drop);
            result.Add(key, new(peak, display, display >= ActivityThreshold ? AudioActivity.Active : AudioActivity.Silent));
        }
        return result;
    }
}

/// <summary>Single-owner sampling state for a UI scheduler. A suspended or replaced view drops pending frames.</summary>
public sealed class MeterSampler(IAudioMeterSource source, TimeProvider? timeProvider = null)
{
    private readonly ActivityMeters meters = new();
    private readonly TimeProvider clock = timeProvider ?? TimeProvider.System;
    private bool visible;
    private bool sampling;
    private long generation;
    private long? lastSample;

    public void SetVisible(bool value)
    {
        if (visible == value)
            return;
        visible = value;
        generation++;
        lastSample = null;
        meters.Reset();
    }

    public async Task<MeterFrame?> SampleAsync(Func<IReadOnlyList<MixedSession>> getTopology, string? endpointId = null)
    {
        if (!visible || sampling)
            return null;

        var currentGeneration = generation;
        sampling = true;
        try
        {
            var samples = await source.ReadPeaksAsync(endpointId);
            if (currentGeneration != generation)
                return null;

            var now = clock.GetTimestamp();
            var elapsed = lastSample is { } last ? clock.GetElapsedTime(last, now) : TimeSpan.Zero;
            lastSample = now;
            return meters.Update(getTopology(), samples, elapsed);
        }
        finally
        {
            sampling = false;
        }
    }
}
