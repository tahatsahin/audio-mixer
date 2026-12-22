# AudioMix roadmap

This roadmap follows the [implementation audit](AUDIT.md). Keep the working
session discovery, classifier, mixer, and WPF structure. Use the existing
application ports to extend behavior in small, testable changes.

## Completed

- Solution structure and Windows playback discovery, with audio sessions keyed
  by endpoint and instance ID.
- Embedded classification rules and persistent, case-insensitive overrides.
- Independent application and category volume/mute and linear ChatMix.
- WPF mixer with category columns, application rows, category reassignment,
  default output display, and event-driven refresh.
- Audit repair for Chrome's default category and continued mixing when
  classification preferences cannot be read.
- Process and package identity, friendly metadata, cached icons, expanded
  classification rules, and reset to automatic classification.
- Session peak sampling and maximum-of-session activity indicators in the
  application cards and category columns.
- Separate ChatMix balance, gain and effective-volume readouts, a keyboard
  accessible center reset, and one live mixer host per Windows session.
- Monitored playback endpoint selection, separate Windows playback and
  communications defaults, physical master volume and mute, and resume rebind.
- Tray mixer controls and configurable Windows global shortcuts with conflict
  reporting and optional ChatMix feedback.
- Active-render endpoint filtering, stable application identity improvements,
  shared slider interaction, and the tray Quick Mixer.
- Final stability audit and regression coverage for external Windows volume
  edits during exit.

## 1. Stabilize the existing mixer

1. **High — device and session recovery.** Verify default switching, unplug and
   reconnect, inactive-to-expired transitions, and Windows Audio service restart.
   Add a bounded retry for failed endpoint manager setup if reproduced. Check
   shutdown during callback bursts and verify that failures cannot terminate the
   audio queue or strand callers.
2. **Medium — application metadata verification.** Exercise packaged apps,
   protected processes, and process-exit races on Windows. The desktop now tries
   captured icon sources across associated sessions and initializes COM
   explicitly. Add diagnostics for individual lookup failures if needed.
3. **Medium — performance and lifecycle evidence.** Record baseline CPU, managed
   memory, and handle use when idle, dragging controls, and cycling devices.
   Add native or Windows harness coverage for callback ordering and sustained
   session churn. Use measurements to justify preference caching, queue limits,
   and app/icon-cache eviction.

## Deferred

- **Multi-endpoint management.** AudioMix continues to monitor one endpoint
  at a time.
- **Global hotkeys.** New or expanded global hotkey work is deferred. Existing
  configured shortcuts remain supported.
- **Profiles.** Additional mixer profiles and profile switching are deferred.
- Virtual audio drivers, output routing, equalizers, and game overlays are
  outside the final audit scope.
