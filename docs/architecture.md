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
group session IDs by the mixer's application identity. The Windows adapter
resolves executable and package metadata at session registration. Icon lookup
runs off the dispatcher and uses the captured Shell sources with a bounded
cache and distinct in-app fallbacks.
WPF uses device-independent layout and a PerMonitorV2 application manifest.
Reusable mixer, fader, meter, and compact button templates live in the desktop
theme. The view handles native drag gestures and popup focus. Moving, resetting
or changing an application still goes through view-model commands and the
existing classification and mixer services.

The desktop samples activity through the separate `IAudioMeterSource` port.
The Windows adapter reads NAudio session peak meters on its existing MTA worker.
The desktop uses one shared timer and limits it to one in-flight batch. Meter
ticks do not rebuild mixer snapshots or write volume. See [activity meters](activity-meters.md).

## Audio and settings assumptions

- The MVP controls sessions exposed by documented Core Audio APIs on Windows
  render endpoints. Audio remains routed through Windows and works with
  standard playback devices. The app does not record audio or install a
  virtual driver. [Microsoft Core Audio session model](https://learn.microsoft.com/en-us/windows/win32/coreaudio/audio-sessions)
- Classification uses case-insensitive executable basenames with an optional
  `.exe` suffix. User overrides precede embedded rules, followed by metadata
  providers and Other. Windows system sounds are recognized from the session
  flag. A rule still applies to every process with that basename, even when
  full executable paths distinguish their mixer identities.
- The Steam provider reads a cached inventory of installed applications from
  local library metadata. Infrastructure supplies the Windows installation
  paths. Application refreshes the inventory off the dispatcher and matches
  session executable paths without consulting Windows audio APIs or changing
  application identities. [Classification](classification.md)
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
- A named host lease limits desktop and diagnostics mixing to one writer per
  Windows session. The desktop monitors one endpoint, either the Windows
  multimedia playback default or a manually selected endpoint ID. Leaving
  an available endpoint restores its sessions to application base volume
  and mute. Device selection changes AudioMix scope independently of
  Windows defaults and routing.
- The Windows adapter reads and changes endpoint volume and mute through
  `IAudioEndpointVolume`. Its callback invalidates the device snapshot.
  Master changes do not participate in the session formula or in interpreting
  external session edits. Multimedia and communications defaults are tracked
  separately. A Windows resume notification triggers a bounded rebind of the
  enumerator, session managers, and master subscriptions on the MTA worker.
- Application mixer state groups by packaged app ID or executable path when
  available, with executable filename as a fallback. Unidentified
  sessions have independent controls, and Windows system sounds have a shared
  identity. The mixer initializes base volume from the first observed session
  and preserves mute if any of the application's initial sessions are muted.
  Later sessions inherit the established values. The desktop restores saved
  base values when it starts.
  See the [mixing guide](mixing.md) for lifecycle and verification details.
- Classification preferences are per-user JSON behind an Application port.
  The portable file adapter uses an exclusive writer lock and same-directory
  replacement so readers see complete preference snapshots. Audio session
  metadata is supplied by the existing audio port. The classifier has no
  dependency on Windows, audio drivers, or the file system.
- Desktop preferences and mixer base state use versioned per-user JSON beside
  classification overrides. Both stores share the atomic replacement helper.
  The desktop coalesces profile changes with a single debounce timer. Only
  stable application keys enter the saved mixer profile. Exit cleanup checks
  session values against writes from the current host before restoring.
  See [settings](settings.md) for restart and error recovery behavior.
- The tray and global shortcuts dispatch through the desktop view model using
  the same mixer and endpoint commands as the visible controls. An independent
  Windows message-only window owns documented hotkey registrations and releases
  them when the shortcuts change or the desktop exits. Hidden windows pause
  meter sampling while the existing session monitor keeps working.
