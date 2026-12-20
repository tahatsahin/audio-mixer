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

## 1. Stabilize the existing mixer

1. **High — competing writers.** Reproduce the two-mixer event-context conflict
   with an isolated session. Prevent two active mix writers in the same Windows
   session or otherwise distinguish AudioMix writes across hosts. Verify that
   diagnostics can inspect state while the desktop mixes without feeding output
   back into either host's base volume.
2. **High — device and session recovery.** Verify default switching, unplug and
   reconnect, inactive-to-expired transitions, and Windows Audio service restart.
   Add a bounded retry for failed endpoint manager setup if reproduced. Check
   shutdown during callback bursts and verify that failures cannot terminate the
   audio queue or strand callers.
3. **Medium — application metadata verification.** Exercise packaged apps,
   protected processes, and process-exit races on Windows. The desktop now tries
   captured icon sources across associated sessions and initializes COM
   explicitly. Add diagnostics for individual lookup failures if needed.
4. **Medium — performance and lifecycle evidence.** Record baseline CPU, managed
   memory, and handle use when idle, dragging controls, and cycling devices.
   Add native or Windows harness coverage for callback ordering and sustained
   session churn. Use measurements to justify preference caching, queue limits,
   and app/icon-cache eviction.

## 2. Expose data the mixer already has

- Show numeric balance position and independently labeled Game and Chat gains.
  At center, both gains should read 100%. The slider position and per-side
  gains are different quantities.
- Show effective volume or attenuation alongside application base volume, plus a
  visible distinction between an application mute and inherited category mute.
  Bind to the existing policy and mixed-session state so the UI shares the
  engine's calculation.

## 3. Add missing audio controls as separate changes

- **Meters.** Add a narrow peak-level abstraction using documented Core Audio
  metering. Sample at a bounded rate only while the UI needs updates. Verify
  peak response, mute behavior and CPU cost. No audio capture is needed.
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
