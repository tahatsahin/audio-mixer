using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace AudioMix.Infrastructure.Windows;

internal sealed class EndpointNotifications(Action changed, Action<string> disconnected) : IMMNotificationClient
{
    public void OnDeviceStateChanged(string id, DeviceState state)
    {
        if (state == DeviceState.Active)
            changed();
        else
            disconnected(id);
    }

    public void OnDeviceAdded(string id) => changed();
    public void OnDeviceRemoved(string id) => disconnected(id);

    public void OnDefaultDeviceChanged(DataFlow flow, Role role, string id)
    {
        if (flow == DataFlow.Render && role is Role.Console or Role.Multimedia or Role.Communications)
            changed();
    }

    public void OnPropertyValueChanged(string id, PropertyKey key) => changed();
}

[ComVisible(true), ClassInterface(ClassInterfaceType.None)]
internal sealed class EndpointVolumeCallback(Action changed) : IEndpointVolumeCallback
{
    public int OnNotify(IntPtr notification)
    {
        changed();
        return 0;
    }
}

[ComVisible(true), ClassInterface(ClassInterfaceType.None)]
internal sealed class SessionCreatedCallback(Func<IntPtr, bool> enqueue) : ISessionCreatedCallback
{
    public int OnSessionCreated(IntPtr session)
    {
        Marshal.AddRef(session);
        if (!enqueue(session))
            Marshal.Release(session);
        return 0;
    }
}

[ComVisible(true), ClassInterface(ClassInterfaceType.None)]
internal sealed class SessionNotifications(
    Action changed, Action ended, Action<float, bool, Guid> volumeChanged, Action<string> iconChanged) : IAudioSessionEvents
{
    public int OnStateChanged(AudioSessionState state)
    {
        if (state == AudioSessionState.AudioSessionStateExpired)
            ended();
        else
            changed();
        return 0;
    }

    public int OnSessionDisconnected(AudioSessionDisconnectReason reason)
    {
        ended();
        return 0;
    }

    public int OnSimpleVolumeChanged(float volume, bool muted, ref Guid context)
    {
        volumeChanged(volume, muted, context);
        return 0;
    }

    public int OnDisplayNameChanged(string name, ref Guid context) => 0;
    public int OnIconPathChanged(string path, ref Guid context)
    {
        iconChanged(path);
        return 0;
    }
    public int OnChannelVolumeChanged(uint count, IntPtr volumes, uint channel, ref Guid context) => 0;
    public int OnGroupingParamChanged(ref Guid grouping, ref Guid context) => 0;
}
