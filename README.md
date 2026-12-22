# AudioMix

AudioMix is a hardware-independent Windows desktop mixer for automatic audio
session discovery, application classification, per-app and category volume, and
Game/Chat balance.

AudioMix provides a WPF desktop mixer for Windows playback sessions,
application and category volume and mute, and Game/Chat balance.
Category reassignments persist as classification overrides.

## Build and verify

Use Windows with the .NET 10 SDK and access to NuGet.org for package restore.
From the repository root, run:

```powershell
dotnet --version
dotnet sln AudioMix.slnx list
dotnet build AudioMix.slnx
dotnet test AudioMix.slnx --no-build
dotnet run --project src/AudioMix.Desktop --no-build
```

Check that the SDK is .NET 10, all six projects are listed, and the build
reports zero warnings and errors. The xUnit suite checks session-volume bounds,
classification, preference persistence, and mixing.

See [Release builds](docs/BUILD.md), [packaging and supported platforms](docs/PACKAGING.md),
and the [public release checklist](docs/RELEASING.md).

See the [architecture decisions](docs/architecture.md) and
[development roadmap](docs/ROADMAP.md). See the [implementation audit](docs/AUDIT.md)
for confirmed gaps and verification status. Follow the [diagnostics verification
guide](docs/windows-audio-verification.md) to check live Windows audio. See the
[classification guide](docs/classification.md) for rule and override commands
and the [mixing guide](docs/mixing.md) to verify the mixer. The
[desktop guide](docs/desktop.md) covers the WPF controls and manual checks.
See [playback devices](docs/playback-devices.md) for monitored endpoint
selection, physical master controls, and recovery checks.
See [activity meters](docs/activity-meters.md) for the sampling rate and
performance checks.
See [Settings](docs/settings.md) for per-user persistence, startup and tray
behavior, diagnostics, and manual checks.
See [tray controls and global shortcuts](docs/hotkeys-and-tray.md) to
configure keyboard controls and ChatMix feedback.
See the [performance and stability audit](docs/PERFORMANCE.md) for measured
Windows adapter results and desktop profiling steps.
