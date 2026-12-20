# Development roadmap

0. **Foundation.** Set up the six projects, dependency direction, and build
   conventions. Verify project discovery, restore, and a clean build.
1. **Windows audio engine.** Enumerate playback devices and sessions,
   monitor endpoint and session changes, and expose per-session volume and
   mute controls. Provide a diagnostics console for Windows verification.
2. **Domain and use cases.** Define stable application identity,
   categories, override precedence, settings ports, and volume and mute
   policies. Specify the Game/Chat curve and test calculations with xUnit.
3. **Mixing and persistence.** Apply per-app and category volume and Game/Chat
   balance to live sessions. Reconcile external changes, prevent feedback
   loops, and persist user preferences. Test orchestration with fake ports.
4. **Desktop UI.** Add the WPF entry point, dependency injection, and MVVM
   controls for sessions, classifications, volume, mute, and balance.
5. **MVP verification.** Add diagnostic logging for lifecycle and error
   handling. Verify behavior on multiple standard playback devices and
   measure idle resource use.
