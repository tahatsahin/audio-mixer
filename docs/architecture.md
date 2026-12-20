# Architecture decisions

## Project boundaries

| Project | Target | Direct project references | Responsibility |
| --- | --- | --- | --- |
| Core | net10.0 | None | Domain models and deterministic classification and mixing policies |
| Application | net10.0 | Core | Use cases, audio and settings ports, embedded classification rules, and portable JSON preferences |
| Infrastructure.Windows | net10.0-windows | Application | NAudio and documented Core Audio adapters and Windows session metadata |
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
enable nullable reference types and implicit usings. The desktop entry point
composes the Windows adapter, mixer, and preferences and injects them into the
MVVM presentation layer.

The desktop consumes the audio engine's change channel and reconciles through
the mixer. It coalesces pending slider edits by control and uses published
snapshots to refresh controls without sending another edit. Application rows
group session IDs by the mixer's application identity. Icon lookup runs off
the dispatcher and uses Windows Shell file icons with an in-app fallback.
WPF uses device-independent layout and a PerMonitorV2 application manifest.

## Audio and settings assumptions

- The MVP controls sessions exposed by documented Core Audio APIs on Windows
  render endpoints. Audio remains routed through Windows and works with
  standard playback devices. The app does not record audio or install a
  virtual driver. [Microsoft Core Audio session model](https://learn.microsoft.com/en-us/windows/win32/coreaudio/audio-sessions)
- Phase 2 uses exact executable filenames with ordinal case-insensitive
  matching. An executable override wins over the Windows system-sounds
  indicator and embedded JSON rules. Unmatched sessions default to Other.
  Sessions sharing a filename share classification across PIDs and endpoints,
  while their session keys remain separate for live controls. Distinct
  applications with the same executable filename share a rule.
- Phase 3 keeps base volume, category volume, ChatMix balance, application
  mute, and category mute independent. Core computes effective volume as the
  product of base volume, category volume, and the linear ChatMix gain.
  Effective mute is the logical OR of the application and category flags.
  The coordinator always evaluates from its stored application base.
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
- Writes target the requested session only. The Windows adapter tags its
  writes with a unique event context. It keeps the notification baseline
  current for those writes and publishes revisioned external edits only for
  changed fields from another context. The mixer consumes each edit once.
  External volume edits become a new base before applying category and balance
  gains. External mute edits change application mute independently.
- Application mixer state is shared by executable filename. Unidentified
  sessions have independent controls, and Windows system sounds have a shared
  identity. The mixer initializes base volume from the first observed session
  and preserves mute if any of the application's initial sessions are muted.
  Later sessions inherit the established values. Mixing state is in memory.
  See the [mixing guide](mixing.md) for lifecycle and verification details.
- Classification preferences are per-user JSON behind an Application port.
  The portable file adapter uses an exclusive writer lock and same-directory
  replacement so readers see complete preference snapshots. Audio session
  metadata is supplied by the existing audio port. The classifier has no
  dependency on Windows, audio drivers, or the file system.
