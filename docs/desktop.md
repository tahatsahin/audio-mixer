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

## Slider interaction verification

ChatMix has a 42 DIP interactive band and a 36 DIP thumb target around its
16 DIP visual thumb. Compact master and application sliders have 24 DIP
targets. The vertical fader uses a 36 × 24 DIP thumb target and a 19 × 13
DIP visual thumb. The shared template keeps these areas inside their cells.

- Click the empty space above or below the ChatMix rail, away from the thumb.
  The value should move immediately to the clicked position. Hold and drag
  outside the slider, then release and move the pointer. The slider should
  follow during the drag and stop following on release.
- Drag from the transparent space near the thumb. The thumb should follow
  without jumping on press. Repeat on the master, a category fader, and an
  application slider. Check that the pointer does not adjust a neighboring
  slider or toggle a mute control.
- Hover and roll the wheel by one detent. The hovered slider should move one
  step. Move off the slider and verify that the enclosing list scrolls normally.
  Tab to the slider and check the focus outline and arrow keys.
- Double-click ChatMix and check both balance percentages return to 50% and
  both gains to 100%. Repeat with **Center**. Confirm that left reduces Game,
  right reduces Chat, and moving a vertical fader up raises its volume.
- Repeat at 100%, 125%, 150%, and 200% Windows display scaling. Check the
  pointer targets, center marker, focus outline, and spacing between controls.

An isolated Windows WPF window using the shared template passed pointer and
keyboard checks at 100% scaling. The checks covered click-to-position,
dragging outside and back inside, capture release, wheel and keyboard steps,
double-click reset, and starting a drag within the transparent thumb target.
Live checks at 125%, 150%, and 200% remain manual.

## Mixer appearance verification

Before and after client-area captures are in `artifacts/ui-polish`. They
use the same simulated sessions, with a 1170 × 695 DIP desktop viewport and
a 565 × 420 DIP compact viewport rendered at 200% equivalent pixel density.
An off-screen WPF check also verified independent scrolling with a crowded
category at both viewport sizes. Native title bar rendering,
display scaling changes, live audio, and tray behavior still need a Windows
desktop session for verification.

- Play audio in one application per category. Check that the single activity
  meter beside each category fader rises from the bottom. The meter indicates
  the highest session peak in that category. App cards retain their own
  activity meters below their volume controls.
- Fill one category with enough applications to scroll. Verify its list
  scrolls independently while the faders and other lists stay in place.
  At a narrow window width, use the mixer’s horizontal scrollbar to reach
  all five columns. The playback selector, master controls, ChatMix and
  status bar remain visible.
- Verify an application with a long display name shows an ellipsis and its
  tooltip shows the full name. Tab through mute and application actions,
  open the menu from the keyboard, and check the muted and focused states.
- Recheck ChatMix and category fader interactions using the slider steps
  above, then open Settings and restore the app from the tray.

## Layout verification

The redesign is checked with off-screen WPF renders using simulated sessions.
The layout checks cover all combinations of 1280×720, 1920×1080, 2560×1440
and 3840×2160 at 100%, 125%, 150% and 200% equivalents. Captures are saved in
`artifacts/ui-redesign`. Because the renders show client content only, use
a live Windows window to verify the title bar, Snap, maximize and minimize,
mixed-DPI monitor changes, and mouse drag and drop.
