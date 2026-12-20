# AudioMix

AudioMix is a hardware-independent Windows desktop mixer for automatic audio
session discovery, application classification, per-app and category volume, and
Game/Chat balance.

Phase 1 provides a Windows session adapter and a diagnostics console. Desktop
remains a WPF library until the UI phase.

## Build and verify

Use Windows with the .NET 10 SDK and access to NuGet.org for package restore.
From the repository root, run:

```powershell
dotnet --version
dotnet sln AudioMix.slnx list
dotnet build AudioMix.slnx
dotnet test AudioMix.slnx --no-build
```

Check that the SDK is .NET 10, all six projects are listed, and the build
reports zero warnings and errors. The xUnit suite checks session-volume bounds.

See the [architecture decisions](docs/architecture.md) and
[development roadmap](docs/roadmap.md). Follow the [diagnostics verification
guide](docs/windows-audio-verification.md) to check live Windows audio.
