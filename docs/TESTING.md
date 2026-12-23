# AudioMix testing and release verification

Run from the repository root on Windows with the .NET SDK and WPF targeting
pack installed.

```powershell
dotnet build AudioMix.slnx -c Debug
dotnet test AudioMix.slnx -c Debug --no-build
dotnet build AudioMix.slnx -c Release
dotnet test AudioMix.slnx -c Release --no-build
dotnet run --project src/AudioMix.Diagnostics -c Release --no-build -- devices
dotnet run --project src/AudioMix.Desktop -c Release --no-build
```

The automated suite exercises mixer gain and mute, external edit ordering,
settings and override persistence, endpoint list filtering, activity
aggregation, and application identity. The shutdown regression covers volume
changes arriving through two Windows session notifications in a different
order from enumeration, across all exit policies. An existing regression
exercises a physical readback before its notification.

The Windows desktop test loads both WPF windows with a shared sample mixer.
It checks native pointer-to-value mapping, rendered segment geometry, gain
mapping, and Reset at the five ChatMix acceptance positions. Set
`AUDIOMIX_CHATMIX_SCREENSHOTS` to an absolute output directory before running
the test to capture the 25%, 50%, and 75% positions.

The desktop tests also verify text and structured tooltips against the dark
theme. For a manual check, hover over Settings, a mute button, ChatMix, and
an application name. Confirm that the tooltip text is readable and that
the tooltip closes when the pointer leaves. Repeat in Quick Mixer.

The prior audit's Debug and Release runs each passed 137 tests with zero
build warnings.
The isolated Windows Quick Mixer probe also checked outside-click and Escape
dismissal, shared master volume bindings, overflow focus, and off-thumb
drag capture. Twenty input-probe cycles reused one HWND and detached the
bindings when hidden. The final close released the HWND. Simulated placement
covered all four taskbar edges and a 200% pixel footprint.
At 100% Windows scaling the isolated slider probe checked click-to-position,
dragging outside and back inside, capture release, wheel and keyboard steps,
and double-click reset. Live read-only diagnostics found 15 render endpoints
and exposed the three active choices. Explorer tray clicks, real Windows
Volume Mixer changes, physical device recovery, and live mixed-DPI transitions
remain manual.

## Manual Windows verification

| Area | Steps and expected behavior |
| --- | --- |
| Tray and Quick Mixer | Close the Full Mixer to tray with non-default levels and mute. Right-click the tray icon to open the Quick Mixer. Right-click again, press Escape, and click outside on separate runs. Each dismisses it once. Left-click restores the Full Mixer. Repeat from the Explorer overflow and after switching to the traditional menu in Settings. |
| Sliders and shared state | Click above the ChatMix rail, drag past the window bounds, release, and move the pointer. The slider follows only through release and the popup stays open during the drag. Scroll over a slider and use Tab and arrow keys. At physical positions 0%, 25%, 50%, 75%, and 100%, check that the left Chat segment ends at the thumb and the right Game segment starts there. Check that Reset and double-click return to 50/50 and that both mixers agree for endpoint master, balance and category controls. |
| DPI and placement | Test 100%, 125%, 150% and 200% Windows scaling, a negative-coordinate monitor, Explorer overflow, and auto-hide or alternate taskbar edges where supported. Verify the entire popup fits the work area, sliders respond across the expanded targets, and short work areas can scroll. |
| Mixer and Windows synchronization | Use a known test endpoint and record its original levels. Move an application's Windows Volume Mixer slider, mute/unmute it, and change endpoint master while AudioMix is active. Verify the application base, applied gain and independent master. Exercise center and both ChatMix endpoints, category and application mute, and multiple sessions from one app. Restore starting values. |
| Device and session lifecycle | Compare the AudioMix list with Windows Sound output and inspect IDs using `devices`. Switch Windows defaults, unplug and reconnect a selected USB or Bluetooth endpoint, then suspend and resume Windows. Start and exit a playback process and verify sessions recover or expire. Check system sounds, packaged apps and protected processes for safe icon fallback. |
| Persistence and exit | Drag several sliders and inspect `%LOCALAPPDATA%\AudioMix\settings.json` timestamps. Verify changes are saved after the debounce interval. Restart and check settings, category overrides and device preference. Exercise each documented exit policy on a test endpoint. With confirmation enabled, issue Exit repeatedly, cancel once, and confirm once. Make an external Windows edit immediately before exit and check that it is preserved. |
| Performance | Compare visible meters, hidden or tray-only operation and repeated popup cycles in a Release run. Record process CPU time, working set, private bytes, handles, and GDI/USER counts before and after warm-up. Measure in-game behavior separately if required. |

The [audit](AUDIT.md) and [performance measurements](PERFORMANCE.md)
distinguish automated tests, live read-only diagnostics, isolated WPF probes,
and manual checks on the full application.
