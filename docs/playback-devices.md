# Playback devices and endpoint master controls

The monitored playback dropdown lists **Follow Windows default** and the
active Windows render endpoints, using their friendly names. It includes
each stable Core Audio endpoint ID once. Endpoints with the same friendly
name can have different IDs. If a manually selected endpoint becomes
unavailable, AudioMix shows that status below the dropdown, retains the
preference, and resumes monitoring when the same ID returns.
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
while offline. The selection persists across runs.

## Enumeration and diagnostics

The engine keeps a full Core Audio render inventory for device lifecycle and
diagnostics. Active state gates both opening audio interfaces and inclusion
in the normal dropdown. Capture endpoints are outside this enumeration.
Default roles and optional device container IDs describe each endpoint.
Multiple endpoints can share a container, so dropdown identity uses the
endpoint ID. [Core Audio enumeration](https://learn.microsoft.com/en-us/windows/win32/api/mmdeviceapi/nf-mmdeviceapi-immdeviceenumerator-enumaudioendpoints) · [Device container IDs](https://learn.microsoft.com/en-us/windows-hardware/drivers/install/devpkey-device-containerid)

The previous dropdown projected the complete render inventory into selectable
rows and could append a disconnected saved selection. On the verification
machine, the full inventory contained 15 unique render endpoints, including
11 not present and one unplugged. The old projection would show 16 rows
including Follow mode. The corrected projection shows four rows including
Follow mode and the three active outputs: 27G4 (NVIDIA High Definition Audio),
Speakers (Logitech G733 Gaming Headset), and Realtek Digital Output. Several
unavailable endpoints shared names with other entries. The Logitech endpoint
held all three default roles and produced a single choice. The three active
endpoints matched the outputs reported by the user. No additional active
endpoints were found on this machine.

`devices` logs the inventory without listing application sessions. `list`
and `watch` include the same endpoint metadata alongside sessions. If another
machine shows extra active endpoints, collect the IDs, roles, and containers
and compare them with the Windows Sound output selector. Core Audio active
state is the selection criterion, and Windows shell presentation can vary.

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
dotnet run --project src/AudioMix.Diagnostics --no-build -- devices
dotnet run --project src/AudioMix.Desktop --no-build
```

1. Compare the AudioMix dropdown with the Windows quick settings output
   selector. Check that every active render ID has one row and unavailable
   endpoints appear only in diagnostics. If available, assign distinct multimedia and communications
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
   The endpoint should leave the dropdown, its unavailable status should
   appear below it, and its master controls should be disabled. Reconnect it
   and confirm the selection and controls return once if its ID is unchanged.
   Restart while disconnected to verify the preference is retained.
   In Follow mode, confirm that a Windows fallback device is followed instead.
5. Put Windows to sleep with AudioMix running. After waking, check endpoint
   names, scope, session controls, both default roles, and master synchronization.
   Repeat with a built-in endpoint and with a USB or Bluetooth endpoint.

The enumeration fix was verified against the live Windows Core Audio inventory
and with automated tests for availability, duplicate IDs, same-name endpoints,
and list membership after removal and reconnection. Direct visual comparison
and physical hot-plug remain manual checks. Earlier endpoint-control
verification included a Windows endpoint rebind and an independent observer
receiving volume and mute callbacks for an idle non-default endpoint. The
original master settings were restored. An isolated WPF check exercised
selection, external updates without writeback, and a disconnected selection
using fake endpoints. Physical disconnect and sleep/wake remain manual checks.
