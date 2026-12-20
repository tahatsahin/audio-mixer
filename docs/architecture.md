# Architecture decisions

## Project boundaries

| Project | Target | Direct project references | Responsibility |
| --- | --- | --- | --- |
| Core | net10.0 | None | Domain models and deterministic classification and mixing policies |
| Application | net10.0 | Core | Use cases, orchestration, and ports for audio and settings |
| Infrastructure.Windows | net10.0-windows | Application | NAudio and documented Core Audio adapters, Windows application identity, and JSON settings storage |
| Desktop | net10.0-windows | Application, Infrastructure.Windows | WPF views, CommunityToolkit.Mvvm ViewModels, and dependency injection composition root |
| Diagnostics | net10.0-windows | Application, Infrastructure.Windows | Console host for live session inspection and control |
| Tests | net10.0 | Core, Application | xUnit tests for policies and use cases using fake adapters |

Core and Application target plain .NET so policies and use cases can run
without Windows. Windows adapters implement Application ports and keep COM
objects inside Infrastructure. Desktop references Infrastructure to compose
the adapters. ViewModels call Application use cases through injected
dependencies. Diagnostics composes the Windows adapter directly and consumes
the Application audio port. Windows integration tests can use a separate
Windows-targeted test project.

The solution uses the .NET 10 default .slnx format. Shared build settings
enable nullable reference types and implicit usings. The WPF project builds
as a library until it gets an application entry point.

## Audio and settings assumptions

- The MVP controls sessions exposed by documented Core Audio APIs on Windows
  render endpoints. Audio remains routed through Windows and works with
  standard playback devices. The app does not record audio or install a
  virtual driver. [Microsoft Core Audio session model](https://learn.microsoft.com/en-us/windows/win32/coreaudio/audio-sessions)
- A single application can own several sessions. Application preferences
  use a stable application identity where available. Session instance and
  endpoint identity are tracked separately for live controls.
- Classification uses application metadata and rules, with manual overrides
  taking precedence and a fallback for unknown applications. Game/Chat
  balance applies to the assigned categories. Streams mixed into one session
  share its controls.
- Effective volume is derived from the application's base volume, category
  volume, and applicable balance gain. Recompute from the base on each change
  and preserve user mute preferences. The exact balance curve and how external
  volume changes update the base are decisions for the mixing phase.
- Phase 1 tracks every active render endpoint and marks the Windows
  multimedia-role default. Sessions are keyed by endpoint and Core Audio
  session instance ID. PID and executable name are metadata. Windows may
  keep inactive sessions visible, and protected or exited processes can
  have an unavailable executable name.
- The adapter uses NAudio Core Audio types and documented COM interfaces.
  It declares the interfaces needed for explicit endpoint, property-store,
  manager, enumerator, and session ownership where NAudio wrappers do
  not expose it. One MTA worker owns COM calls and releases. Endpoint and
  session subscriptions drive changes, using registration followed by the
  initial enumerator count for session-created notifications. Callback work
  is queued to the worker or signals the bounded change channel. Consumers
  read fresh snapshots after invalidation. The channel can coalesce bursts.
  [Core Audio session notification requirements](https://learn.microsoft.com/en-us/windows/win32/api/audiopolicy/nf-audiopolicy-iaudiosessionmanager2-registersessionnotification)
- Writes target the requested session only. Volume and mute use independent
  setters. The adapter tags its writes with a unique event context, ignores
  the corresponding callback, and publishes one invalidation after a
  successful write. Phase 1 exposes the current Windows session scalar.
  Application base-volume tracking starts with the mixing phase.
- Persist user preferences in per-user JSON through an Application port.
  Live sessions and effective volumes are runtime state. Exact file location,
  schema, and recovery behavior will be defined with the persistence adapter.
