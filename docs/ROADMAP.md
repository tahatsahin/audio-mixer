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

## 2. Expose data the mixer already has

- Add a visible distinction between application mute and inherited category mute.

## 3. Add missing audio controls as separate changes

- **Master volume.** Choose and label the scope first. An AudioMix-wide gain
  and a Windows output endpoint level affect different things. If the goal is
  endpoint volume, add a separate endpoint-volume port with per-device readback
  and notifications; keep session volume and application base independent.
- **Output selection.** Decide whether selection scopes AudioMix to an endpoint
  or changes routing. A mixer-scope selector can use the existing endpoint
  inventory. Treat system-default changes and per-app routing as separate work
  and verify documented platform support before adding them.
- **Mix persistence.** Define which base/category settings and devices to retain
  and how unavailable devices recover. Keep live session IDs and attenuated
  output out of saved base settings, and migrate or extend preferences without
  overwriting classification overrides.
