# Desktop mixer

On Windows, run from the repository root.

```powershell
dotnet build AudioMix.slnx
dotnet test AudioMix.slnx --no-build
dotnet run --project src/AudioMix.Desktop --no-build
```

- Start and stop playback in two applications. Check that the mixer updates
  their rows as Windows creates and expires sessions. Inactive sessions can
  remain visible until Windows expires them. Multiple sessions of the same
  application share a row and display a session count.
- Drag a vertical fader to change its category volume. Use an application
  fader to change its base volume. Toggle each mute independently and confirm
  that clearing category mute preserves application mute.
- Move the balance to the left for Chat, center for full Game and Chat gain,
  and right for Game. Check that Media, System, and Other stay at their
  previous levels.
- Drag an application's icon to a different category, or focus its actions
  button and press Enter to open the keyboard-accessible menu. The row should
  move and its override should survive reopening AudioMix. Use **Reset to
  automatic classification** to remove the override. System Sounds and
  applications without an executable cannot be reassigned.
- In the application menu, **Reset application volume** restores the base
  fader to 100%. **View or hide application details** expands the card with
  session, process, executable path, and effective-level information. Mute,
  category gain, ChatMix and device master remain independent of this reset.
- Open **Settings** to change the activity refresh rate and inspect both
  Windows output defaults. The status bar shows the engine
  state, monitored app and session counts, and any relevant device error.
- Compare both Windows default labels with Sound settings. Choose a monitored
  endpoint and exercise the separate master controls using the
  [playback device guide](playback-devices.md).
- Resize the window and exercise individual category scrolling. Below the
  minimum mixer layout width, scroll horizontally to access all five columns.
  Move the window between monitors using different display scaling percentages
  to check the PerMonitorV2 layout and control hit targets. At a small
  effective viewport the five-column mixer can scroll in both directions
  while the header, ChatMix, and status bar remain visible.

The desktop saves mixer preferences and uses the configured exit behavior.
[Settings and exit behavior](settings.md)

AudioMix keeps resolved executable paths
after a process exits, which lets the icon worker use the file when it is still
available. System Sounds, inaccessible, and unknown applications have distinct
fallback icons.

## Layout verification

The redesign is checked with off-screen WPF renders using simulated sessions.
The layout checks cover all combinations of 1280×720, 1920×1080, 2560×1440
and 3840×2160 at 100%, 125%, 150% and 200% equivalents. Captures are saved in
`artifacts/ui-redesign`. Because the renders show client content only, use
a live Windows window to verify the title bar, Snap, maximize and minimize,
mixed-DPI monitor changes, and mouse drag and drop.
