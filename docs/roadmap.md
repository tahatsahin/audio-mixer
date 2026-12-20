# Development roadmap

0. **Foundation.** Set up the six projects, dependency direction, and build
   conventions. Verify project discovery, restore, and a clean build.
1. **Windows audio engine.** Enumerate playback devices and sessions,
   monitor endpoint and session changes, and expose per-session volume and
   mute controls. Provide a diagnostics console for Windows verification.
2. **Application classification.** Match executable names against embedded
   rules and user overrides. Persist overrides and show categories in diagnostics.
3. **Audio mixing engine.** Apply per-app and category volume and mute, with
   linear Game/Chat balance. Reconcile external Windows changes and test
   the mixing policy and coordinator.
4. **Desktop UI.** Add the WPF entry point, MVVM mixer controls, persistent
   category reassignments, live device and session display, and DPI-aware layout.
5. **MVP verification.** Add diagnostic logging for lifecycle and error
   handling. Verify behavior on multiple standard playback devices and
   measure idle resource use. Persist mixer levels in a later phase.
