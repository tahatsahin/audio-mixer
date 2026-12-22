using System.Threading.Channels;

namespace AudioMix.Application;

public sealed record PlaybackDevice(string Id, string Name, bool IsDefault)
{
    public bool IsAvailable { get; init; } = true;
    public bool IsDefaultCommunications { get; init; }
    public bool IsDefaultConsole { get; init; }
    public string? NativeState { get; init; }
    public Guid? ContainerId { get; init; }
    public float? MasterVolume { get; init; }
    public bool? MasterMuted { get; init; }
}

public static class PlaybackEndpointChoices
{
    public static IEnumerable<PlaybackDevice> Available(IEnumerable<PlaybackDevice> inventory) =>
        inventory.Where(device => device.IsAvailable)
            .DistinctBy(device => device.Id, StringComparer.Ordinal);
}

public readonly record struct SessionKey(string DeviceId, string InstanceId);

public enum SessionState { Inactive, Active }

public readonly record struct ExternalSessionEdit<T>(long Revision, T Value);

public sealed record PlaybackSession(
    SessionKey Key, uint ProcessId, string? ExecutableName,
    bool IsSystemSounds, SessionState State, float Volume, bool IsMuted)
{
    public AudioMix.Core.ApplicationMetadata? Identity { get; init; }

    // Revisions increase across sessions for each audio engine instance.
    public ExternalSessionEdit<float>? ExternalVolume { get; init; }
    public ExternalSessionEdit<bool>? ExternalMute { get; init; }
}

public sealed class AudioSessionUnavailableException(string message, Exception? inner = null)
    : InvalidOperationException(message, inner);

public sealed record AudioSnapshot(
    IReadOnlyList<PlaybackDevice> Devices, IReadOnlyList<PlaybackSession> Sessions,
    IReadOnlyList<string> Errors);

public interface IAudioEngine
{
    // Edge-triggered invalidation. Consumers can await this alongside their own cancellation.
    ChannelReader<bool> Changes { get; }

    Task<AudioSnapshot> GetSnapshotAsync();
    Task SetVolumeAsync(SessionKey key, SessionVolume volume);
    Task SetMuteAsync(SessionKey key, bool muted);
}

public interface IPlaybackEndpointControl
{
    Task SetEndpointVolumeAsync(string endpointId, SessionVolume volume);
    Task SetEndpointMuteAsync(string endpointId, bool muted);
    Task RecoverEndpointsAsync(CancellationToken cancellationToken);
}

public interface IConditionalSessionControl
{
    Task SetVolumeIfCurrentAsync(SessionKey key, SessionVolume expected, SessionVolume replacement);
    Task SetMuteIfCurrentAsync(SessionKey key, bool expected, bool replacement);
}
