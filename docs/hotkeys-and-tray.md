# Tray controls and global shortcuts

The AudioMix notification-area icon opens the mixer on double-click. Its menu
includes Open mixer, Increase Game balance, Increase Chat balance, Reset
ChatMix, Toggle Game mute, Toggle Chat mute, Settings, and Exit.

Start minimized, minimize to tray, and close to tray use the existing General
settings. Use **Exit** to stop the mixer and apply the configured audio exit
behavior. Hidden or minimized windows keep the audio engine running and pause
visual meter sampling. Opening the mixer resumes sampling.

## Set up shortcuts

Open **Settings → Shortcuts**. Enter a chord such as `Ctrl+Alt+G`, leave unused
actions blank, and select **Apply shortcuts**. Shortcuts are unassigned by
default. Supported keys include letters, digits, F1–F11, arrows, Home, End,
Insert, Delete, PageUp, PageDown, and Space. Use Ctrl or Alt and optionally
Shift. Windows-key combinations and F12 are excluded.

The ChatMix step is 1–50 percentage points, shared by tray actions and global
shortcuts. The default is 5. Device master shortcuts move the monitored
endpoint's scalar by five percentage points. The Show or hide shortcut can
restore the window even when audio is unavailable.

The editor rejects duplicate assignments before saving. If Windows or another
program already owns a shortcut, the remaining bindings stay active and the
unavailable shortcut is listed under the editor and in diagnostics. Pick a
different chord or release the conflict and apply again. AudioMix persists the
requested bindings so they can be retried on the next launch.

Global shortcuts use a Windows message-only window and suppress keyboard
auto-repeat. Registrations are released on reassignment and exit. Optional
ChatMix feedback uses a brief Windows tray notification and is off by default.
Windows notification settings can suppress it. [RegisterHotKey](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-registerhotkey), [WM_HOTKEY](https://learn.microsoft.com/en-us/windows/win32/inputdev/wm-hotkey)

## Manual verification

```powershell
dotnet build AudioMix.slnx
dotnet test AudioMix.slnx --no-build
dotnet run --project src/AudioMix.Desktop --no-build
```

1. Assign shortcuts, set a custom ChatMix step, and apply. Try entering the
   same chord twice and verify that the previous shortcuts remain active.
2. Minimize or close to tray, use the tray ChatMix commands and shortcuts, then
   reopen the mixer to check balance and mute. Confirm that activity meters
   resume only once the window is visible.
3. Use an idle test endpoint to verify the master shortcuts and restore its
   original level afterward. Enable feedback and try a ChatMix shortcut from
   another Windows application.
4. Assign a chord used by another application and verify that AudioMix reports
   the conflict. Release the chord in that application and apply again.
5. Use the tray Exit action and verify the configured exit behavior. Launch
   AudioMix again and confirm that the shortcuts, step, and feedback setting
   are restored.
