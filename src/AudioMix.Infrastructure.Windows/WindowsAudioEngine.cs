using System.Runtime.InteropServices;
using System.Threading.Channels;
using AudioMix.Application;
using AudioMix.Core;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using static System.Runtime.InteropServices.Marshal;

namespace AudioMix.Infrastructure.Windows;

public sealed class WindowsAudioEngine : IAudioEngine, IAudioMeterSource, IPlaybackEndpointControl,
    IConditionalSessionControl, IAsyncDisposable
{
    private const int NotFound = unchecked((int)0x80070490);
    private const uint AllComContexts = 23;
    private static readonly Guid DeviceEnumeratorClass = new("BCDE0395-E52F-467C-8E3D-C4579291692E");
    private static readonly PropertyKey ContainerIdProperty = new(new Guid("8C7ED206-3F8A-4827-B3AB-AE9E1FAEFC6C"), 2);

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
    private string? defaultCommunicationsDevice;
    private string? defaultConsoleDevice;
    private int topologyQueued;
    private bool endpointInventoryCurrent;
    private long externalRevision;

    public WindowsAudioEngine()
    {
        notifications = new EndpointNotifications(QueueTopologyChange, QueueEndpointDisconnection);
        var thread = new Thread(Run) { IsBackground = true, Name = "AudioMix Core Audio" };
        thread.SetApartmentState(ApartmentState.MTA);
        thread.Start();
    }

    public ChannelReader<bool> Changes => changes.Reader;

    public Task<IReadOnlyDictionary<SessionKey, float>> ReadPeaksAsync(string? endpointId = null) =>
        InvokeAsync<IReadOnlyDictionary<SessionKey, float>>(() =>
        {
            var peaks = new Dictionary<SessionKey, float>();
            foreach (var endpoint in endpoints.Values)
            {
                if (endpointId is not null && endpoint.Id != endpointId)
                    continue;

                foreach (var session in endpoint.Sessions.Values.ToArray())
                {
                    if (session.MeterUnsupported)
                        continue;

                    try
                    {
                        // This wrapper shares the session's RCW and registers no callbacks.
                        session.MeterControl ??= new AudioSessionControl(session.Control);
                        if (session.MeterControl.AudioMeterInformation is { } meter)
                            peaks.Add(session.Key, meter.MasterPeakValue);
                    }
                    catch (COMException ex) when (IsDisconnected(ex))
                    {
                        RemoveSession(endpoint, session);
                        SignalChange();
                    }
                    catch (Exception ex) when (ex is NotImplementedException or NotSupportedException)
                    {
                        session.MeterUnsupported = true;
                    }
                    catch (Exception ex) when (ex is COMException or UnauthorizedAccessException)
                    {
                        // A failed sample is unavailable, rather than a silent signal.
                    }
                }
            }
            return peaks;
        });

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
                    sessions.Add(new PlaybackSession(session.Key, session.Identity.ProcessId, session.Identity.ExecutableName,
                        session.IsSystemSounds,
                        state == AudioSessionState.AudioSessionStateActive ? SessionState.Active : SessionState.Inactive,
                        volume, muted)
                    {
                        Identity = session.Identity,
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
            endpoints.Values.Select(ReadPlaybackDevice).ToArray(),
            sessions.ToArray(), errors.ToArray());
    });

    public Task SetVolumeAsync(SessionKey key, SessionVolume volume) =>
        WriteAsync(key, control => control.SetMasterVolume(volume.Value, writeContext));

    public Task SetMuteAsync(SessionKey key, bool muted) =>
        WriteAsync(key, control => control.SetMute(muted, writeContext));

    public Task SetVolumeIfCurrentAsync(SessionKey key, SessionVolume expected, SessionVolume replacement) =>
        WriteAsync(key, control =>
        {
            control.GetMasterVolume(out var actual);
            if (Math.Abs(actual - expected.Value) <= 0.000001f)
                control.SetMasterVolume(replacement.Value, writeContext);
        });

    public Task SetMuteIfCurrentAsync(SessionKey key, bool expected, bool replacement) =>
        WriteAsync(key, control =>
        {
            control.GetMute(out var muted);
            if (muted == expected)
                control.SetMute(replacement, writeContext);
        });

    public Task SetEndpointVolumeAsync(string endpointId, SessionVolume volume) =>
        WriteEndpointAsync(endpointId, control => control.SetMasterVolumeLevelScalar(volume.Value, writeContext));

    public Task SetEndpointMuteAsync(string endpointId, bool muted) =>
        WriteEndpointAsync(endpointId, control => control.SetMute(muted, writeContext));

    private Task WriteEndpointAsync(string endpointId, Action<IEndpointMasterVolume> write) => InvokeAsync(() =>
    {
        EnsureStarted();
        if (!endpoints.TryGetValue(endpointId, out var endpoint) || !endpoint.IsAvailable ||
            endpoint.MasterVolume is not { } control)
            throw new InvalidOperationException("The selected playback endpoint has no available master control.");

        try { write(control); }
        catch (COMException ex) when (IsDisconnected(ex))
        {
            QueueTopologyChange();
            throw new InvalidOperationException("The selected playback endpoint disconnected.", ex);
        }
        SignalChange();
        return true;
    });

    public async Task RecoverEndpointsAsync(CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                if (await InvokeAsync(() =>
                    {
                        ResetDevices();
                        var recovered = EnsureStarted();
                        SignalChange();
                        return recovered;
                    }).ConfigureAwait(false))
                    return;
            }
            catch (COMException) when (attempt < 2)
            {
                // Audio services may still be starting after wake.
            }
            if (attempt < 2)
                await Task.Delay(TimeSpan.FromMilliseconds(500 * (attempt + 1)), cancellationToken)
                    .ConfigureAwait(false);
        }
        throw new InvalidOperationException("Playback endpoint enumeration did not recover after resume.");
    }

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
                {
                    try { action(); }
                    catch (Exception ex) when (ex is COMException or InvalidComObjectException or UnauthorizedAccessException)
                    {
                        RecordError("Audio notification", ex);
                        SignalChange();
                    }
                }
            }
        }
        finally
        {
            try
            {
                ResetDevices();
            }
            finally
            {
                changes.Writer.TryComplete();
                stopped.TrySetResult();
            }
        }
    }

    private void ResetDevices()
    {
        endpointInventoryCurrent = false;
        if (devices is not null)
        {
            try { devices.UnregisterEndpointNotificationCallback(notifications); }
            catch (COMException ex) { RecordError("Unregister endpoint notifications", ex); }
            finally { ReleaseComObject(devices); }
            devices = null;
        }
        foreach (var endpoint in endpoints.Values)
            CloseEndpoint(endpoint);
        endpoints.Clear();
        defaultDevice = defaultCommunicationsDevice = defaultConsoleDevice = null;
    }

    private bool EnsureStarted()
    {
        if (devices is not null)
            return endpointInventoryCurrent || RefreshEndpoints();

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

        return RefreshEndpoints();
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
            if (endpoints.TryGetValue(id, out var endpoint))
            {
                endpoint.State = null;
                CloseEndpoint(endpoint);
            }
            RefreshEndpoints();
            SignalChange();
        });
    }

    private string? GetDefaultId(Role role)
    {
        try
        {
            devices!.GetDefaultAudioEndpoint(DataFlow.Render, role, out var currentDefault);
            try { currentDefault.GetId(out var id); return id; }
            finally { ReleaseComObject(currentDefault); }
        }
        catch (COMException ex) when (ex.HResult == NotFound)
        {
            return null;
        }
        catch (COMException ex)
        {
            RecordError($"Query default {role} playback device", ex);
            return null;
        }

    }

    private bool RefreshEndpoints()
    {
        endpointInventoryCurrent = false;
        if (devices is null)
            return false;

        defaultDevice = GetDefaultId(Role.Multimedia);
        defaultCommunicationsDevice = GetDefaultId(Role.Communications);
        defaultConsoleDevice = GetDefaultId(Role.Console);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            devices!.EnumAudioEndpoints(DataFlow.Render, DeviceState.All, out var collection);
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
                        if (!seen.Add(id))
                            continue;
                        if (!endpoints.TryGetValue(id, out var endpoint))
                        {
                            endpoint = new Endpoint(id);
                            endpoints.Add(id, endpoint);
                        }
                        try
                        {
                            device.GetState(out var state);
                            endpoint.State = state;
                        }
                        catch (COMException ex)
                        {
                            endpoint.State = null;
                            RecordError("Read playback device state", ex);
                        }
                        try { ReadEndpointProperties(device, endpoint); }
                        catch (COMException ex) { RecordError("Read playback device properties", ex); }
                        if (!endpoint.IsAvailable)
                        {
                            CloseEndpoint(endpoint);
                            continue;
                        }
                        if (endpoint.MasterVolume is null)
                        {
                            try
                            {
                                OpenMasterVolume(endpoint, device);
                            }
                            catch (Exception ex) when (ex is COMException or UnauthorizedAccessException)
                            {
                                // Some endpoints do not expose a master scalar.
                            }
                        }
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
            return false;
        }

        foreach (var id in endpoints.Keys.Where(id => !seen.Contains(id)).ToArray())
        {
            CloseEndpoint(endpoints[id]);
            endpoints.Remove(id);
        }
        endpointInventoryCurrent = true;
        return true;
    }

    private static void ReadEndpointProperties(IDevice device, Endpoint endpoint)
    {
        device.OpenPropertyStore(0, out var properties);
        try
        {
            properties.GetValue(PropertyKeys.PKEY_Device_FriendlyName, out var value);
            try
            {
                endpoint.Name = value.Value as string ?? "Unknown";
            }
            finally { PropVariantClear(ref value); }

            endpoint.ContainerId = null;
            try
            {
                properties.GetValue(ContainerIdProperty, out var container);
                try
                {
                    if (PropVariantToGUID(in container, out var id) == 0 && id != Guid.Empty)
                        endpoint.ContainerId = id;
                }
                finally { PropVariantClear(ref container); }
            }
            catch (COMException)
            {
                // Container metadata is optional.
            }
        }
        finally { ReleaseComObject(properties); }
    }

    private PlaybackDevice ReadPlaybackDevice(Endpoint endpoint)
    {
        float? master = null;
        bool? muted = null;
        if (endpoint.MasterVolume is { } volume)
        {
            try
            {
                volume.GetMasterVolumeLevelScalar(out var value);
                master = value is >= 0f and <= 1f ? value : null;
                volume.GetMute(out var isMuted);
                muted = isMuted;
            }
            catch (Exception ex) when (ex is COMException or UnauthorizedAccessException)
            {
                // An invalidated device has no current master reading.
            }
        }

        return new PlaybackDevice(endpoint.Id, endpoint.Name, endpoint.Id == defaultDevice)
        {
            IsAvailable = endpoint.IsAvailable,
            IsDefaultCommunications = endpoint.Id == defaultCommunicationsDevice,
            IsDefaultConsole = endpoint.Id == defaultConsoleDevice,
            NativeState = endpoint.State?.ToString(),
            ContainerId = endpoint.ContainerId,
            MasterVolume = master,
            MasterMuted = muted
        };
    }

    private void OpenMasterVolume(Endpoint endpoint, IDevice device)
    {
        device.Activate(typeof(IEndpointMasterVolume).GUID, AllComContexts, IntPtr.Zero, out var service);
        var master = (IEndpointMasterVolume)service;
        var callback = new EndpointVolumeCallback(SignalChange);
        try { master.RegisterControlChangeNotify(callback); }
        catch
        {
            ReleaseComObject(master);
            throw;
        }
        endpoint.MasterVolume = master;
        endpoint.MasterCallback = callback;
    }

    [DllImport("ole32.dll", ExactSpelling = true)]
    private static extern int PropVariantClear(ref PropVariant value);

    [DllImport("propsys.dll", ExactSpelling = true)]
    private static extern int PropVariantToGUID(in PropVariant value, out Guid guid);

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
                CloseSessions(endpoint);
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
            var identity = WindowsApplicationIdentity.Resolve(pid, system);
            if (!system && details.GetIconPath(out var iconPath) >= 0 && !string.IsNullOrWhiteSpace(iconPath))
                identity = identity with { SessionIconPath = iconPath };
            volume.GetMasterVolume(out var initialVolume);
            volume.GetMute(out var initialMute);
            var session = new Session(new SessionKey(endpoint.Id, instanceId), control, volume,
                identity, system);
            session.NotifiedVolume = initialVolume;
            session.NotifiedMute = initialMute;
            session.Callback = new SessionNotifications(SignalChange, () => work.Writer.TryWrite(() =>
            {
                RemoveSession(endpoint, session);
                SignalChange();
            }), (newVolume, muted, context) =>
                work.Writer.TryWrite(() => ObserveVolumeNotification(endpoint, session, newVolume, muted, context)),
                path => work.Writer.TryWrite(() =>
                {
                    if (!session.IsSystemSounds && endpoint.Sessions.TryGetValue(instanceId, out var current) &&
                        ReferenceEquals(current, session))
                    {
                        session.Identity = session.Identity with { SessionIconPath = path };
                        SignalChange();
                    }
                }));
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
        if (endpoint.MasterVolume is { } master)
        {
            endpoint.MasterVolume = null;
            try { master.UnregisterControlChangeNotify(endpoint.MasterCallback!); }
            catch (COMException ex) { RecordError("Unregister endpoint master notifications", ex); }
            finally { ReleaseComObject(master); }
            endpoint.MasterCallback = null;
        }
        CloseSessions(endpoint);
    }

    private void CloseSessions(Endpoint endpoint)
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
        finally
        {
            session.MeterControl?.Dispose();
            ReleaseComObject(session.Control);
        }
    }

    private void SignalChange() => changes.Writer.TryWrite(true);

    private void RecordError(string operation, Exception ex)
    {
        if (errors.Count == 16)
            errors.RemoveAt(0);
        errors.Add($"{operation} (0x{ex.HResult:X8}) {ex.Message}");
    }

    private static bool IsDisconnected(COMException ex) =>
        (uint)ex.HResult is 0x88890004 or 0x88890010 or 0x80010108 or 0x80070490;

    private sealed class Endpoint(string id)
    {
        public string Id { get; } = id;
        public string Name { get; set; } = "Unknown";
        public Guid? ContainerId { get; set; }
        public DeviceState? State { get; set; }
        public bool IsAvailable => State == DeviceState.Active;
        public ISessionManager? Manager { get; set; }
        public IEndpointMasterVolume? MasterVolume { get; set; }
        public EndpointVolumeCallback? MasterCallback { get; set; }
        public SessionCreatedCallback? Callback { get; set; }
        public Dictionary<string, Session> Sessions { get; } = new(StringComparer.Ordinal);
    }

    private sealed record Session(SessionKey Key, IAudioSessionControl Control, ISessionVolume Volume,
        ApplicationMetadata Identity, bool IsSystemSounds)
    {
        public ApplicationMetadata Identity { get; set; } = Identity;
        public AudioSessionControl? MeterControl { get; set; }
        public bool MeterUnsupported { get; set; }
        public SessionNotifications? Callback { get; set; }
        public float NotifiedVolume { get; set; }
        public bool NotifiedMute { get; set; }
        public ExternalSessionEdit<float>? ExternalVolume { get; set; }
        public ExternalSessionEdit<bool>? ExternalMute { get; set; }
    }
}
