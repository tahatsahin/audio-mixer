using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Channels;
using AudioMix.Application;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using static System.Runtime.InteropServices.Marshal;

namespace AudioMix.Infrastructure.Windows;

public sealed class WindowsAudioEngine : IAudioEngine, IAsyncDisposable
{
    private const int NotFound = unchecked((int)0x80070490);
    private const uint AllComContexts = 23;
    private static readonly Guid DeviceEnumeratorClass = new("BCDE0395-E52F-467C-8E3D-C4579291692E");

    private readonly Channel<Action> work = Channel.CreateUnbounded<Action>(new() { SingleReader = true });
    private readonly Channel<bool> changes = Channel.CreateBounded<bool>(new BoundedChannelOptions(1)
    {
        FullMode = BoundedChannelFullMode.DropWrite
    });
    private readonly TaskCompletionSource stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Dictionary<string, Endpoint> endpoints = new(StringComparer.Ordinal);
    private readonly Guid writeContext = Guid.NewGuid();
    private readonly EndpointNotifications notifications;
    private readonly List<string> errors = [];
    private IDeviceEnumerator? devices;
    private string? defaultDevice;
    private int topologyQueued;
    private long externalRevision;

    public WindowsAudioEngine()
    {
        notifications = new EndpointNotifications(QueueTopologyChange, QueueEndpointDisconnection);
        var thread = new Thread(Run) { IsBackground = true, Name = "AudioMix Core Audio" };
        thread.SetApartmentState(ApartmentState.MTA);
        thread.Start();
    }

    public ChannelReader<bool> Changes => changes.Reader;

    public Task<AudioSnapshot> GetSnapshotAsync() => InvokeAsync(() =>
    {
        EnsureStarted();
        var sessions = new List<PlaybackSession>();
        foreach (var endpoint in endpoints.Values)
        {
            foreach (var session in endpoint.Sessions.Values.ToArray())
            {
                try
                {
                    ThrowExceptionForHR(session.Control.GetState(out var state));
                    if (state == AudioSessionState.AudioSessionStateExpired)
                    {
                        RemoveSession(endpoint, session);
                        continue;
                    }

                    session.Volume.GetMasterVolume(out var volume);
                    session.Volume.GetMute(out var muted);
                    sessions.Add(new PlaybackSession(session.Key, session.ProcessId, session.Executable,
                        session.IsSystemSounds,
                        state == AudioSessionState.AudioSessionStateActive ? SessionState.Active : SessionState.Inactive,
                        volume, muted)
                    {
                        ExternalVolume = session.ExternalVolume,
                        ExternalMute = session.ExternalMute
                    });
                }
                catch (COMException ex)
                {
                    RecordError("Read session", ex);
                    if (IsDisconnected(ex))
                        RemoveSession(endpoint, session);
                }
            }
        }

        return new AudioSnapshot(
            endpoints.Values.Select(e => new PlaybackDevice(e.Id, e.Name, e.Id == defaultDevice)).ToArray(),
            sessions.ToArray(), errors.ToArray());
    });

    public Task SetVolumeAsync(SessionKey key, SessionVolume volume) =>
        WriteAsync(key, control => control.SetMasterVolume(volume.Value, writeContext));

    public Task SetMuteAsync(SessionKey key, bool muted) =>
        WriteAsync(key, control => control.SetMute(muted, writeContext));

    private Task WriteAsync(SessionKey key, Action<ISessionVolume> write) => InvokeAsync(() =>
    {
        EnsureStarted();
        if (!endpoints.TryGetValue(key.DeviceId, out var endpoint) ||
            !endpoint.Sessions.TryGetValue(key.InstanceId, out var session))
            throw new AudioSessionUnavailableException("The audio session is no longer available.");

        try
        {
            ThrowExceptionForHR(session.Control.GetState(out var state));
            if (state == AudioSessionState.AudioSessionStateExpired)
            {
                RemoveSession(endpoint, session);
                SignalChange();
                throw new AudioSessionUnavailableException("The audio session has expired.");
            }
            write(session.Volume);
        }
        catch (COMException ex) when (IsDisconnected(ex))
        {
            RemoveSession(endpoint, session);
            SignalChange();
            throw new AudioSessionUnavailableException("The audio session disconnected.", ex);
        }
        SignalChange();
        return true;
    });

    public ValueTask DisposeAsync()
    {
        work.Writer.TryComplete();
        return new ValueTask(stopped.Task);
    }

    private Task<T> InvokeAsync<T>(Func<T> action)
    {
        var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!work.Writer.TryWrite(() =>
        {
            try { result.SetResult(action()); }
            catch (Exception ex) { result.SetException(ex); }
        }))
            result.SetException(new ObjectDisposedException(nameof(WindowsAudioEngine)));
        return result.Task;
    }

    private void Run()
    {
        try
        {
            while (work.Reader.WaitToReadAsync().AsTask().GetAwaiter().GetResult())
            {
                while (work.Reader.TryRead(out var action))
                    action();
            }
        }
        finally
        {
            try
            {
                if (devices is not null)
                {
                    try { devices.UnregisterEndpointNotificationCallback(notifications); }
                    catch (COMException ex) { RecordError("Unregister endpoint notifications", ex); }
                    finally { ReleaseComObject(devices); }
                }
                foreach (var endpoint in endpoints.Values)
                    CloseEndpoint(endpoint);
                endpoints.Clear();
            }
            finally
            {
                changes.Writer.TryComplete();
                stopped.TrySetResult();
            }
        }
    }

    private void EnsureStarted()
    {
        if (devices is not null)
            return;

        var enumerator = (IDeviceEnumerator)Activator.CreateInstance(
            Type.GetTypeFromCLSID(DeviceEnumeratorClass, throwOnError: true)!)!;
        try
        {
            enumerator.RegisterEndpointNotificationCallback(notifications);
            devices = enumerator;
        }
        catch
        {
            ReleaseComObject(enumerator);
            throw;
        }

        RefreshEndpoints();
    }

    private void QueueTopologyChange()
    {
        if (Interlocked.Exchange(ref topologyQueued, 1) != 0)
            return;
        work.Writer.TryWrite(() =>
        {
            Interlocked.Exchange(ref topologyQueued, 0);
            RefreshEndpoints();
            SignalChange();
        });
    }

    private void QueueEndpointDisconnection(string id)
    {
        work.Writer.TryWrite(() =>
        {
            if (endpoints.Remove(id, out var endpoint))
                CloseEndpoint(endpoint);
            RefreshEndpoints();
            SignalChange();
        });
    }

    private void RefreshEndpoints()
    {
        try
        {
            devices!.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia, out var currentDefault);
            try { currentDefault.GetId(out defaultDevice); }
            finally { ReleaseComObject(currentDefault); }
        }
        catch (COMException ex) when (ex.HResult == NotFound)
        {
            defaultDevice = null;
        }
        catch (COMException ex)
        {
            defaultDevice = null;
            RecordError("Query default playback device", ex);
        }

        var active = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            devices!.EnumAudioEndpoints(DataFlow.Render, DeviceState.Active, out var collection);
            try
            {
                collection.GetCount(out var count);
                for (uint index = 0; index < count; index++)
                {
                    IDevice? device = null;
                    try
                    {
                        collection.Item(index, out device);
                        device.GetId(out var id);
                        active.Add(id);
                        if (!endpoints.TryGetValue(id, out var endpoint))
                        {
                            endpoint = new Endpoint(id);
                            endpoints.Add(id, endpoint);
                        }
                        try { endpoint.Name = ReadFriendlyName(device); }
                        catch (COMException ex) { RecordError("Read playback device name", ex); }
                        if (endpoint.Manager is null)
                            OpenEndpoint(endpoint, device);
                    }
                    catch (COMException ex)
                    {
                        RecordError("Open playback device", ex);
                    }
                    finally
                    {
                        if (device is not null)
                            ReleaseComObject(device);
                    }
                }
            }
            finally { ReleaseComObject(collection); }
        }
        catch (COMException ex)
        {
            RecordError("Enumerate playback devices", ex);
            return;
        }

        foreach (var id in endpoints.Keys.Where(id => !active.Contains(id)).ToArray())
        {
            CloseEndpoint(endpoints[id]);
            endpoints.Remove(id);
        }
    }

    private static string ReadFriendlyName(IDevice device)
    {
        device.OpenPropertyStore(0, out var properties);
        try
        {
            properties.GetValue(PropertyKeys.PKEY_Device_FriendlyName, out var value);
            try
            {
                return value.Value as string ?? "Unknown";
            }
            finally { PropVariantClear(ref value); }
        }
        finally { ReleaseComObject(properties); }
    }

    [DllImport("ole32.dll", ExactSpelling = true)]
    private static extern int PropVariantClear(ref PropVariant value);

    private void OpenEndpoint(Endpoint endpoint, IDevice device)
    {
        device.Activate(typeof(ISessionManager).GUID, AllComContexts, IntPtr.Zero, out var service);
        var manager = (ISessionManager)service;
        var callback = new SessionCreatedCallback(pointer => work.Writer.TryWrite(() =>
        {
            try
            {
                if (ReferenceEquals(endpoint.Manager, manager))
                {
                    AddSession(endpoint, (IAudioSessionControl)GetObjectForIUnknown(pointer));
                    SignalChange();
                }
            }
            finally { Release(pointer); }
        }));

        try
        {
            manager.RegisterSessionNotification(callback);
            endpoint.Manager = manager;
            endpoint.Callback = callback;
            manager.GetSessionEnumerator(out var enumerator);
            try
            {
                enumerator.GetCount(out var count);
                for (var index = 0; index < count; index++)
                {
                    try
                    {
                        enumerator.GetSession(index, out var session);
                        AddSession(endpoint, session);
                    }
                    catch (COMException ex) { RecordError("Enumerate session", ex); }
                }
            }
            finally { ReleaseComObject(enumerator); }
        }
        catch
        {
            if (endpoint.Manager is not null)
                CloseEndpoint(endpoint);
            else
                ReleaseComObject(manager);
            throw;
        }
    }

    private void AddSession(Endpoint endpoint, IAudioSessionControl control)
    {
        var retained = false;
        try
        {
            if (control is not IAudioSessionControl2 details || control is not ISessionVolume volume)
                return;
            ThrowExceptionForHR(details.GetSessionInstanceIdentifier(out var instanceId));
            ThrowExceptionForHR(details.GetState(out var state));
            if (state == AudioSessionState.AudioSessionStateExpired || endpoint.Sessions.ContainsKey(instanceId))
                return;

            ThrowExceptionForHR(details.GetProcessId(out var pid));
            var system = details.IsSystemSoundsSession() == 0;
            var session = new Session(new SessionKey(endpoint.Id, instanceId), control, volume,
                pid, system ? null : ResolveExecutable(pid), system);
            volume.GetMasterVolume(out var initialVolume);
            volume.GetMute(out var initialMute);
            session.NotifiedVolume = initialVolume;
            session.NotifiedMute = initialMute;
            session.Callback = new SessionNotifications(SignalChange, () => work.Writer.TryWrite(() =>
            {
                RemoveSession(endpoint, session);
                SignalChange();
            }), (newVolume, muted, context) =>
                work.Writer.TryWrite(() => ObserveVolumeNotification(endpoint, session, newVolume, muted, context)));
            ThrowExceptionForHR(control.RegisterAudioSessionNotification(session.Callback));
            endpoint.Sessions.Add(instanceId, session);
            retained = true;
        }
        catch (COMException ex)
        {
            RecordError("Register session", ex);
        }
        finally
        {
            if (!retained)
                ReleaseComObject(control);
        }
    }

    private void ObserveVolumeNotification(Endpoint endpoint, Session session, float volume, bool muted,
        Guid context)
    {
        if (!endpoint.Sessions.TryGetValue(session.Key.InstanceId, out var current) ||
            !ReferenceEquals(current, session))
            return;

        if (context != writeContext)
        {
            if (session.NotifiedVolume != volume)
                session.ExternalVolume = new(++externalRevision, volume);
            if (session.NotifiedMute != muted)
                session.ExternalMute = new(++externalRevision, muted);
            SignalChange();
        }
        session.NotifiedVolume = volume;
        session.NotifiedMute = muted;
    }

    private void CloseEndpoint(Endpoint endpoint)
    {
        var manager = endpoint.Manager;
        endpoint.Manager = null;
        if (manager is not null)
        {
            try { manager.UnregisterSessionNotification(endpoint.Callback!); }
            catch (COMException ex) { RecordError("Unregister playback device", ex); }
            finally { ReleaseComObject(manager); }
            endpoint.Callback = null;
        }

        foreach (var session in endpoint.Sessions.Values.ToArray())
            RemoveSession(endpoint, session);
    }

    private void RemoveSession(Endpoint endpoint, Session session)
    {
        if (!endpoint.Sessions.TryGetValue(session.Key.InstanceId, out var current) ||
            !ReferenceEquals(current, session))
            return;

        endpoint.Sessions.Remove(session.Key.InstanceId);
        try { ThrowExceptionForHR(session.Control.UnregisterAudioSessionNotification(session.Callback!)); }
        catch (COMException ex) { RecordError("Unregister session", ex); }
        finally { ReleaseComObject(session.Control); }
    }

    private void SignalChange() => changes.Writer.TryWrite(true);

    private void RecordError(string operation, COMException ex)
    {
        if (errors.Count == 16)
            errors.RemoveAt(0);
        errors.Add($"{operation} (0x{ex.HResult:X8}) {ex.Message}");
    }

    private static bool IsDisconnected(COMException ex) =>
        (uint)ex.HResult is 0x88890004 or 0x88890010 or 0x80010108 or 0x80070490;

    private static string? ResolveExecutable(uint pid)
    {
        if (pid == 0 || pid > int.MaxValue)
            return null;
        try
        {
            using var process = Process.GetProcessById((int)pid);
            return process.MainModule?.ModuleName;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception)
        {
            return null;
        }
    }

    private sealed class Endpoint(string id)
    {
        public string Id { get; } = id;
        public string Name { get; set; } = "Unknown";
        public ISessionManager? Manager { get; set; }
        public SessionCreatedCallback? Callback { get; set; }
        public Dictionary<string, Session> Sessions { get; } = new(StringComparer.Ordinal);
    }

    private sealed record Session(SessionKey Key, IAudioSessionControl Control, ISessionVolume Volume,
        uint ProcessId, string? Executable, bool IsSystemSounds)
    {
        public SessionNotifications? Callback { get; set; }
        public float NotifiedVolume { get; set; }
        public bool NotifiedMute { get; set; }
        public ExternalSessionEdit<float>? ExternalVolume { get; set; }
        public ExternalSessionEdit<bool>? ExternalMute { get; set; }
    }
}
