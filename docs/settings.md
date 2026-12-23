# AudioMix settings

Open **Settings** from the mixer header or the tray menu. The desktop continues
to use the existing audio, classification, and mixer services.

| Tab | Controls |
| --- | --- |
| General | Start with Windows, start minimized, minimize or close to tray, tray icon right-click behavior, activate the existing mixer on a second launch, confirm exit, and reset desktop preferences |
| Audio | Follow the Windows playback default or choose a preferred monitor, set meter refresh rate, choose how session levels are left on exit, and reset the mixer |
| Classification | View, edit and save, or remove individual executable overrides. Reset all returns applications to automatic classification. |
| Appearance | Inactive application visibility and expanded technical session details |
| Shortcuts | Global shortcut assignments, ChatMix step size, and optional tray feedback |
| Diagnostics | Version, engine status, connected endpoints, active monitored sessions, file locations, and copy to clipboard |

Only one live mixer is permitted per Windows session. The **Activate existing
window** option controls what a second desktop launch does. It does not enable
competing mixers. The tray menu provides **Open mixer**, **Settings**, and
**Exit** so closing to tray can be distinguished from exiting. It also exposes
ChatMix actions. [Tray and global shortcuts](hotkeys-and-tray.md)
Start with Windows manages an AudioMix entry in the current user's Run key.
[Windows Run keys](https://learn.microsoft.com/en-us/windows/win32/setupapi/run-and-runonce-registry-keys)

## What is saved

AudioMix uses `%LOCALAPPDATA%\AudioMix`. Versioned `settings.json` holds desktop
preferences, device selection, meter rate, window bounds, and mixer base
values. Application preferences use the existing stable application identity
and never persist process IDs, endpoint session IDs, or effective attenuated
volumes. Changes are saved after roughly 850 ms of inactivity. A normal exit
flushes pending changes. Writes use same-directory temporary files and atomic
replacement. Endpoint master volume and mute remain Windows settings.
Older files may contain the retired Full Mixer `Compact` preference.
AudioMix ignores that field on load and omits it on the next settings save.

The existing `classification-overrides.json` remains the source for both
diagnostics and the desktop. Classification edits are explicit and use the
same locked atomic writer. `AudioMix.log` records lifecycle events and reported
errors and rolls to `AudioMix.log.previous` at about 128 KiB.

Invalid settings are moved to a uniquely named `settings.json.corrupt-…` backup
where possible and safe defaults are loaded. Unsupported future versions or
failed backups leave the original settings file untouched. Out-of-range fields
use safe defaults when the file can otherwise be read. Invalid classification
files keep their existing recovery behavior and are preserved for correction.

## Exit, restart, and reset

- **Normal exit** flushes the profile and uses the selected audio exit mode.
  Remove mix effects removes category and ChatMix attenuation and category mute
  while retaining application base and mute. Restore original levels returns
  reachable sessions to the volume and mute observed before AudioMix first
  touched them, updated to reflect later reported Windows edits. Leave current
  output performs no cleanup writes. Physical master levels are unaffected.
- **External changes** take priority over cleanup. AudioMix compares each
  field it plans to restore with the last value it wrote. The Windows worker
  checks the live value again immediately before writing. A differing volume
  or mute is left alone. Windows exposes separate read and write calls, so a
  simultaneous edit between those calls cannot be guaranteed to win.
- **Crash or force close** leaves the last session output in Windows. Only
  changes that made it through the debounce are saved. AudioMix does not
  attempt post-crash restoration from an old session snapshot.
- **Windows shutdown** requests a best-effort flush and cleanup without
  blocking or cancelling shutdown. Windows may end the process before either
  finishes.
- **Restart** restores validated desktop preferences and saved mixer base
  values. A manual endpoint remains selected if disconnected, and controls
  resume when that endpoint's ID returns. Window placement falls back to the
  standard location if the saved bounds are outside the visible desktop.
- **Reset desktop preferences** resets startup, tray, appearance, device and
  meter choices and retains window placement, mixer levels and overrides.
  **Reset mixer settings** resets app and category volumes to full, mutes off,
  and ChatMix to center, leaving endpoint master and overrides independent.
  **Reset all overrides** clears classification overrides only. Each reset
  requests confirmation.

## Manual verification

```powershell
dotnet build AudioMix.slnx
dotnet test AudioMix.slnx --no-build
dotnet run --project src/AudioMix.Desktop --no-build
```

1. Change category and application faders, balance, mute, appearance, and the
   monitored device. Close and reopen AudioMix. Check the values and window
   bounds. Try minimizing or closing to the tray and use the tray's Exit command.
2. With the window hidden, launch AudioMix again with activation enabled and
   disabled. Check that the existing mixer remains the only writer.
3. Use a disposable executable override to exercise save, remove, and
   automatic classification. Check that mixer reset leaves the override and
   device master state alone.
4. Test each audio exit mode with a disposable playback session. Change that
   session in Windows Volume Mixer just before exit and check that a newer
   differing value is preserved. Restore the test session when finished.
5. On a test Windows account, enable start with Windows and verify a sign-in
   with start minimized. Exercise Windows shutdown and restart separately.
