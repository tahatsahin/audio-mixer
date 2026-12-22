# Tray controls and global shortcuts

Left-click the AudioMix notification-area icon to open or restore the Full
Mixer. Right-click it to toggle the Quick Mixer. Click another window or
press Escape to dismiss it. **Settings → General → Tray icon right-click**
can switch to the traditional context menu immediately. Existing settings
files default to the Quick Mixer.

The Quick Mixer shows the monitored playback endpoint, endpoint master
volume and mute, ChatMix, and the five category faders and mutes. The footer
places **Exit AudioMix** to the right of **Open Full Mixer**. The
overflow provides Full Mixer, Settings, Exit AudioMix, and the existing
tray balance and mute shortcuts. The overflow expands within the same
window so it keeps focus while in use. Both mixer windows bind to the same
view model, audio engine, and preferences. Only the Full Mixer uses visual
meter sampling.

The Quick Mixer is a borderless WPF tool window without a taskbar entry.
AudioMix retains its Windows Forms notification icon and its traditional
menu. Windows Forms does not expose the icon identifier needed to read the
Shell icon rectangle. AudioMix anchors the popup to the tray click's screen
position, uses the monitor work area to infer the taskbar edge, and clamps
its bounds in screen pixels after applying WPF's monitor DPI. Auto-hide falls
back to the nearest screen edge. Small work areas can scroll the contents.
A new popup is created on demand and closed when dismissed. Its close leaves
the application running and releases the popup window handle.

Windows verification with simulated audio state covered activation, outside
click and Escape dismissal, drag capture across the popup boundary, shared
master-volume bindings, overflow focus, and release of the window handle
over 20 open and close cycles. Placement was exercised on the current
monitor and with simulated work areas for all taskbar edges and a 200% pixel
footprint. The captures are in `artifacts/quick-mixer`. Explorer tray gestures,
live audio, mixed-DPI transitions, and exit policies with the real audio engine
are covered by the manual steps below.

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

1. Enable close to tray and close the Full Mixer. Right-click the tray icon
   to open the Quick Mixer, right-click again to close it, then use left-click
   to restore the Full Mixer. Test the icon in the overflow area as well as
   pinned to the taskbar.
2. Verify dismissal by Escape and by clicking outside. Drag an expanded
   slider hit area beyond the popup bounds and release. Open the overflow and
   verify it stays open until a command or dismissal. Confirm that changes
   to ChatMix, master volume, category levels and mute appear in the Full Mixer.
3. Check placement on the available monitors, including different scaling
   percentages, auto-hide, and taskbar edges supported by Windows. Open and
   dismiss repeatedly and confirm only one popup appears and audio keeps
   running. Switch right-click to the traditional menu and back. Restart to
   verify the preference persists. Test explicit Exit from both modes,
   including enabled exit confirmation.
4. Assign shortcuts, set a custom ChatMix step, and apply. Try entering the
   same chord twice and verify that the previous shortcuts remain active.
5. Minimize or close to tray, use the tray ChatMix commands and shortcuts, then
   reopen the mixer to check balance and mute. Confirm that activity meters
   resume only once the window is visible.
6. Use an idle test endpoint to verify the master shortcuts and restore its
   original level afterward. Enable feedback and try a ChatMix shortcut from
   another Windows application.
7. Assign a chord used by another application and verify that AudioMix reports
   the conflict. Release the chord in that application and apply again.
8. Use the tray Exit action and verify the configured exit behavior. Launch
   AudioMix again and confirm that the shortcuts, step, and feedback setting
   are restored.
