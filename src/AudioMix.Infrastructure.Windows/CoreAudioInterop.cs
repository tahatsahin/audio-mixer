using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace AudioMix.Infrastructure.Windows;

// NAudio 2.2.1 does not expose manager/enumerator ownership through its wrappers.
[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IDeviceEnumerator
{
    void EnumAudioEndpoints(DataFlow flow, DeviceState state, out IDeviceCollection devices);
    void GetDefaultAudioEndpoint(DataFlow flow, Role role, out IDevice endpoint);
    void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IDevice endpoint);
    void RegisterEndpointNotificationCallback(IMMNotificationClient callback);
    void UnregisterEndpointNotificationCallback(IMMNotificationClient callback);
}

[ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IDeviceCollection
{
    void GetCount(out uint count);
    void Item(uint index, out IDevice device);
}

[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IDevice
{
    void Activate(in Guid iid, uint clsContext, IntPtr parameters,
        [MarshalAs(UnmanagedType.IUnknown)] out object service);
    void OpenPropertyStore(uint access, out IDevicePropertyStore properties);
    void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    void GetState(out DeviceState state);
}

[ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IDevicePropertyStore
{
    void GetCount(out uint count);
    void GetAt(uint index, out PropertyKey key);
    void GetValue(in PropertyKey key, out PropVariant value);
}

[ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface ISessionManager
{
    void GetAudioSessionControl(in Guid id, uint flags, out IAudioSessionControl session);
    void GetSimpleAudioVolume(in Guid id, uint flags, out ISessionVolume volume);
    void GetSessionEnumerator(out ISessionEnumerator enumerator);
    void RegisterSessionNotification(ISessionCreatedCallback callback);
    void UnregisterSessionNotification(ISessionCreatedCallback callback);
}

[ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface ISessionEnumerator
{
    void GetCount(out int count);
    void GetSession(int index, out IAudioSessionControl session);
}

[ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface ISessionVolume
{
    void SetMasterVolume(float volume, in Guid context);
    void GetMasterVolume(out float volume);
    void SetMute([MarshalAs(UnmanagedType.Bool)] bool muted, in Guid context);
    void GetMute([MarshalAs(UnmanagedType.Bool)] out bool muted);
}

[ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IEndpointMasterVolume
{
    // Keep the native vtable prefix through the mute getter.
    void RegisterControlChangeNotify(IEndpointVolumeCallback callback);
    void UnregisterControlChangeNotify(IEndpointVolumeCallback callback);
    void GetChannelCount(out uint channels);
    void SetMasterVolumeLevel(float level, in Guid context);
    void SetMasterVolumeLevelScalar(float level, in Guid context);
    void GetMasterVolumeLevel(out float level);
    void GetMasterVolumeLevelScalar(out float level);
    void SetChannelVolumeLevel(uint channel, float level, in Guid context);
    void SetChannelVolumeLevelScalar(uint channel, float level, in Guid context);
    void GetChannelVolumeLevel(uint channel, out float level);
    void GetChannelVolumeLevelScalar(uint channel, out float level);
    void SetMute([MarshalAs(UnmanagedType.Bool)] bool muted, in Guid context);
    void GetMute([MarshalAs(UnmanagedType.Bool)] out bool muted);
}

[ComVisible(true), Guid("657804FA-D6AD-4496-8A60-352752AF4F89")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IEndpointVolumeCallback
{
    [PreserveSig]
    int OnNotify(IntPtr notification);
}

[ComVisible(true), Guid("641DD20B-4D41-49CC-ABA3-174B9477BB08")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface ISessionCreatedCallback
{
    [PreserveSig]
    int OnSessionCreated(IntPtr session);
}
