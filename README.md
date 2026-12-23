# AudioMix

AudioMix is a Windows desktop mixer for controlling playback by application, grouping apps into categories, and balancing game audio against voice chat.

[![CI status](https://github.com/tahatsahin/audio-mixer/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/tahatsahin/audio-mixer/actions/workflows/ci.yml)
[![Latest release](https://img.shields.io/github/v/release/tahatsahin/audio-mixer?label=latest%20release)](https://github.com/tahatsahin/audio-mixer/releases)
![Supported platform](https://img.shields.io/badge/Windows%2011-x64-0078D4)
[![MIT license](https://img.shields.io/badge/license-MIT-blue)](LICENSE)

## Full Mixer

![AudioMix Full Mixer showing five category faders, application controls, and ChatMix](docs/images/full-mixer.png)

AudioMix discovers Windows playback sessions and groups them into Game, Chat, Media, System, and Other. Adjust an app or category's volume and mute independently. Use an app's context menu to change its category or return to automatic classification. The device master controls the monitored playback endpoint independently of the session controls.

AudioMix can identify installed Steam games and show their Steam titles. User category overrides still take priority. [Steam detection and diagnostics](docs/classification.md#steam-game-discovery)

## Quick Mixer

![AudioMix tray Quick Mixer showing master volume, ChatMix, and five category controls](docs/images/quick-mixer.png)

Left-click the tray icon to open the Full Mixer. Right-click it to toggle the Quick Mixer, and press Escape or click outside to dismiss it. The Quick Mixer shares the Full Mixer's state. Its **Exit AudioMix** button explicitly exits the application. You can opt into a traditional right-click menu in Settings. Both screenshots use sample audio session data.

## Download and install

Get the [latest stable release](https://github.com/tahatsahin/audio-mixer/releases/latest) for **Windows 11 x64**. Both downloads include the .NET Desktop Runtime and run under normal Windows policies without administrator privileges.

- **Installer** — Run `AudioMix-Setup-<version>-win-x64.exe` and follow the wizard. Setup installs for the current user and adds a Start menu shortcut.
- **Portable ZIP** — Extract the entire `AudioMix-Portable-<version>-win-x64.zip` to a user-writable folder and launch `AudioMix.exe`. Settings and logs still live in your local AppData directory.

See the [installation guide](docs/INSTALLATION.md) for upgrades, uninstall, and SmartScreen information. [Verify the SHA-256 checksums](docs/RELEASING.md#verify-downloads) before running downloaded files.

## Using ChatMix

Assign your game to **Game** and your voice app to **Chat**. Move the thumb left to favor Game or right to favor Chat. **Reset** returns to 50/50. The rail shows Chat's share to the left of the thumb and Game's share to its right.

| Slider position | Chat gain | Game gain |
| --- | ---: | ---: |
| Full Chat | 100% | 0% |
| Center (50/50) | 100% | 100% |
| Full Game | 0% | 100% |

Gain changes linearly between these positions. The balance percentages describe slider position. The gain figures in the table describe attenuation applied on top of the configured mixer levels. Media, System, and Other are unaffected.

## Scope and limitations

- AudioMix monitors one playback endpoint at a time. Select an active endpoint or follow the Windows playback default. Selection leaves Windows defaults and app routing untouched.
- Apps appear as Windows exposes their sessions on the monitored endpoint. Some processes provide limited metadata and may appear with fallback names or icons.
- The meters show session activity. Category meters show the maximum session peak in each category, not a separately mixed audio bus.
- AudioMix uses Windows Core Audio session and endpoint controls. It has no virtual audio driver, equalizer, audio capture, or audio routing.

## Build from source

On Windows, install the .NET 10 SDK selected by `global.json` and run these commands from the repository root.

```powershell
dotnet restore AudioMix.slnx
dotnet build AudioMix.slnx -c Release --no-restore
dotnet test AudioMix.slnx -c Release --no-build
dotnet run --project src/AudioMix.Desktop -c Release --no-build
```

See the [build guide](docs/BUILD.md), [packaging guide](docs/PACKAGING.md), and [manual test checklist](docs/TESTING.md).

## Contributing and license

Read [CONTRIBUTING.md](CONTRIBUTING.md) before opening an issue or pull request. Use [SECURITY.md](SECURITY.md) for vulnerability reports. See the [changelog](CHANGELOG.md) for release changes.

See the [roadmap](ROADMAP.md) for product goals and [GitHub Issues](https://github.com/tahatsahin/audio-mixer/issues) for individual work.

AudioMix is licensed under the [MIT License](LICENSE). Bundled dependencies carry their own [license and attribution notices](docs/PACKAGING.md#bundled-license-notices).
