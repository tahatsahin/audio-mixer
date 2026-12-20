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
- Open an application row's category selector and choose a different category.
  The row should move to the selected column, and the override should survive
  closing and reopening AudioMix. Choose **Automatic** to remove that override
  and recompute the category. Session rows without an executable show a disabled
  selector.
- Compare the header's default output with Windows Sound settings. Hover over
  the output name to see the active playback devices. Switch Windows output
  and confirm the header updates.
- Resize the window and exercise individual category scrolling. Below the
  minimum mixer layout width, scroll horizontally to access all five columns.
  Move the window between monitors using different display scaling percentages
  to check the PerMonitorV2 layout and control hit targets.

The desktop uses the same in-memory volume, mute, and balance settings as the
mixing engine. Closing normally removes category and balance effects and restores
the current application base levels. AudioMix keeps resolved executable paths
after a process exits, which lets the icon worker use the file when it is still
available. System Sounds, inaccessible, and unknown applications have distinct
fallback icons.
