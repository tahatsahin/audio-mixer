using System.Threading.Channels;

namespace AudioMix.Application;

public sealed record PlaybackDevice(string Id, string Name, bool IsDefault);

public readonly record struct SessionKey(string DeviceId, string InstanceId);

public enum SessionState { Inactive, Active }

public sealed record PlaybackSession(
    SessionKey Key, uint ProcessId, string? ExecutableName,
    bool IsSystemSounds, SessionState State, float Volume, bool IsMuted);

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
