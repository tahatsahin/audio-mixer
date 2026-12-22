# Contributing to AudioMix

Use [GitHub Issues](https://github.com/tahatsahin/audio-mixer/issues/new/choose) for reproducible bugs and feature proposals. Follow the [security policy](SECURITY.md) for vulnerability reports. Review screenshots and logs for personal information before attaching them.

## Development

- Follow [AGENTS.md](AGENTS.md) and the [architecture guide](docs/architecture.md). Keep Windows audio access in the infrastructure project and keep mixing logic independently testable.
- Use the Windows and .NET 10 setup in the [build guide](docs/BUILD.md). Run the Release build and all automated tests before opening a pull request.
- Include a regression test for behavior changes where applicable. For Windows audio and tray changes, report the hardware, Windows version, steps, and results using the [manual test checklist](docs/TESTING.md).
- Keep pull requests focused and summarize the change, how you verified it, and any remaining limitations.

Confirm licensing with the maintainer before submitting code intended for distribution. The repository currently has no project license.