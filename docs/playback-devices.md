# Playback devices and endpoint master controls

AudioMix lists Windows playback endpoints using their friendly names and
stable Core Audio IDs. Unplugged or disabled endpoints that Windows still
enumerates appear as unavailable. If a manually selected endpoint leaves the
inventory, AudioMix keeps the selection and waits for the same ID to return.
Reinstalling a device or changing a Bluetooth profile can expose a different
endpoint ID and require a new selection.

- **Windows playback default** is the multimedia playback role.
- **Windows communications default** is the communications playback role.
- **AudioMix monitored playback endpoint** is the scope of the desktop
  application faders, categories, ChatMix, and activity meters. Follow mode
  follows the Windows multimedia role. Manual mode stays on the chosen ID
  until the selection changes. AudioMix displays a count of sessions outside
  this scope.

Selection does not change Windows defaults or reroute streams. When AudioMix
leaves an endpoint, it restores the application base levels on sessions that
are still accessible. A physically disconnected session cannot be restored
while offline. The selection lasts for the current desktop run. Diagnostics
`list` and `watch` continue to show every enumerated endpoint.

The master controls act on the selected endpoint as a whole, including audio
from other applications playing through it. Session levels, mute, and ChatMix
remain independent. Windows master slider and mute changes invalidate the
snapshot through an endpoint volume callback. After Windows resumes, AudioMix
rebinds Core Audio endpoints and notifications, with a bounded retry for
enumeration failures. [Microsoft endpoint volume interface](https://learn.microsoft.com/en-us/windows/win32/api/endpointvolume/nn-endpointvolume-iaudioendpointvolume)

## Manual verification

```powershell
dotnet build AudioMix.slnx
dotnet test AudioMix.slnx --no-build
dotnet run --project src/AudioMix.Diagnostics --no-build -- list
dotnet run --project src/AudioMix.Desktop --no-build
```

1. Compare both default labels with the Playback tab in Windows Sound
   settings. If available, assign distinct multimedia and communications
   devices in Windows and confirm only the playback default drives Follow mode.
2. Select another endpoint in AudioMix. Confirm that Windows defaults and
   existing stream routing stay the same. Play on both endpoints and confirm
   only the monitored endpoint's sessions appear as controllable. Check that
   any previously applied session attenuation is removed on the old endpoint.
3. Use a test endpoint and record its master level and mute state. Change the
   AudioMix master slider and mute, then confirm the same values in Windows.
   Change them in Windows and check AudioMix updates. Compare an application
   base fader before and after each change. Restore the original master values.
4. With a USB or Bluetooth endpoint selected manually, unplug or disconnect it.
   The selector should keep the device and disable its master controls.
   Reconnect it and confirm the controls return if the endpoint ID is unchanged.
   In Follow mode, confirm that a Windows fallback device is followed instead.
5. Put Windows to sleep with AudioMix running. After waking, check endpoint
   names, scope, session controls, both default roles, and master synchronization.
   Repeat with a built-in endpoint and with a USB or Bluetooth endpoint.

Verification included a Windows endpoint rebind and an independent observer
receiving volume and mute callbacks for an idle non-default endpoint. The
original master settings were restored. An isolated WPF check exercised
selection, external updates without writeback, and a disconnected selection
using fake endpoints. Physical disconnect and sleep/wake remain manual checks.
