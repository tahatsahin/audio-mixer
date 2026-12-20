# AudioMix - Agent Instructions

## Project Overview

AudioMix is a lightweight Windows desktop application
for application-based audio mixing, automatic audio
classification and Game/Chat balance control.

The application must be hardware-independent.

## Technology Stack

- C#
- .NET 10
- WPF
- MVVM
- NAudio
- Windows Core Audio API
- CommunityToolkit.Mvvm
- xUnit
- JSON persistence

## Architecture Rules

- Keep UI and audio infrastructure separated.
- Core must not depend on Windows-specific libraries.
- Access Windows audio APIs through abstractions.
- Use dependency injection.
- Keep mixing calculations deterministic and testable.
- Do not introduce virtual audio drivers in the MVP.
- Do not use undocumented Windows APIs in the MVP.

## Audio Rules

- Preserve application base volume independently
  from effective session volume.
- Never repeatedly multiply effective volume.
- Support multiple sessions belonging to one app.
- Handle expired and disconnected audio sessions.
- Handle audio device changes gracefully.
- Avoid feedback loops from volume change events.
- Preserve user mute preferences.
- Do not capture or record audio.
- Handle COM object lifetimes correctly.

## Performance Rules

- Prefer event-driven session monitoring.
- Use bounded polling only when necessary.
- Do not block the UI thread.
- Avoid unnecessary background processes.
- Minimize CPU and memory consumption.

## Development Rules

- Read relevant documentation before implementation.
- Implement only the requested phase.
- Do not implement future features prematurely.
- Add tests for new business logic.
- Run build and tests after every implementation.
- Update documentation when architecture changes.
- Report known limitations and unresolved issues.
- Do not commit or push without user approval.

## Definition of Done

- Project builds successfully.
- Relevant automated tests pass.
- No unexplained build warnings.
- Documentation is updated.
- Manual verification steps are provided.