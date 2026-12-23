# Application classification

AudioMix checks user overrides first, then the
[built-in executable rules](../src/AudioMix.Application/ClassificationRules.json).
It also checks the file version's original executable name against built-in
rules before consulting automatic providers. Windows system sounds default to
System. The final fallback is Other.

Rules match exact executable basenames without regard to case. Both `chrome`
and `CHROME.EXE` identify the same rule. Paths and wildcard patterns are not
rule keys. Volume and mute use resolved application identity, so separate
installations with the same filename can have different mixer levels while
still sharing the same filename-based category override.

Overrides are stored in
`%LOCALAPPDATA%\AudioMix\classification-overrides.json`. The file is a JSON
object with executable filenames as keys and category names as string values.
A missing file means there are no overrides. Invalid JSON, unsupported category
names, and duplicate filenames are reported and preserved for correction.
Audio diagnostics still display sessions and allow controls when preferences
cannot be read. The mixer reports the read error and uses the last valid rules
it loaded, or the built-in rules if no previous load succeeded. Chrome defaults
to Media and follows any existing override. If another AudioMix process is
saving preferences, retry the override command once that save completes.
Choose **Reset to automatic classification** in the application actions menu
to remove the override, or use `override remove <executable>` in diagnostics. Reset only
removes the targeted normalized key. Other overrides remain in place.

## Steam game discovery

The Steam provider uses the Windows per-user and machine Steam installation
paths, plus the standard Program Files locations. It reads `libraryfolders.vdf`
and the local `appmanifest_*.acf` files in each registered library, including
libraries on removable local drives. Steam can be closed. The provider needs
no administrator access or online catalog.

A match requires a desktop session's actual executable path inside an
installed application's `steamapps/common/<installdir>` directory and a
manifest whose AppID matches its filename. Path comparison ignores case and
respects directory boundaries. Steam's client tree, parent process, helper
ownership, and fullscreen state do not imply a game match. Executable
names, original filenames, auxiliary folders, and file descriptions help
exclude launchers, crash reporters, installers, services, and voice
applications. Some Steam-distributed tools and games with unusual executable
layouts remain ambiguous. Use an override if automatic classification is
incorrect or no usable path is available.

For a verified match, the Full Mixer uses the title from Steam's manifest
when available. For example, an audio session from
`FPSChess-Win64-Shipping.exe` appears as **FPS Chess**. The clean title still
applies when a user override selects a different category. Volume and mute
preferences keep their existing application identity, and category overrides
remain keyed by executable filename. If the manifest has no usable title,
AudioMix uses the existing friendly name.

The inventory is refreshed off the UI thread on the next classification
refresh after its 30-second cache window. Installations and removals are
picked up as the cache refreshes. There is no separate polling loop. Reads
are limited to Steam's local library indexes and manifests. Missing or
unreadable metadata is skipped. Restart AudioMix for an immediate clean scan.

Additional stores can implement `IApplicationCategoryProvider` and optionally
`IRefreshableCategoryProvider`. The classifier passes the same
platform-neutral identity to each provider.

## Manual verification

Run these commands from the repository root in PowerShell. Use another unused
test filename if you already have a rule for `AudioMixPhase2Probe.exe`.

```powershell
dotnet build AudioMix.slnx
dotnet test AudioMix.slnx --no-build
dotnet run --project src/AudioMix.Diagnostics --no-build -- classify DISCORD.exe
dotnet run --project src/AudioMix.Diagnostics --no-build -- classify AudioMixPhase2Probe.exe
dotnet run --project src/AudioMix.Diagnostics --no-build -- override set AudioMixPhase2Probe.exe Game
dotnet run --project src/AudioMix.Diagnostics --no-build -- classify AUDIOMIXPHASE2PROBE.EXE
dotnet run --project src/AudioMix.Diagnostics --no-build -- override remove audiomixphase2probe.exe
dotnet run --project src/AudioMix.Diagnostics --no-build -- classify AudioMixPhase2Probe.exe
dotnet run --project src/AudioMix.Diagnostics --no-build -- list
```

Expect Chat for Discord unless you already override it. The probe should show
Other, then Game in a new process, then Other after removal. With two live
sessions for the same executable, confirm that both rows show the same
category and retain distinct session identities.

With Muck, FPS Chess, or another installed Steam game, start playback and run:

```powershell
dotnet run --project src/AudioMix.Diagnostics -c Release --no-build -- list
dotnet run --project src/AudioMix.Diagnostics -c Release --no-build -- classify-path 'D:\SteamLibrary\steamapps\common\Muck\Muck.exe'
```

Replace the example path with the installed executable path. The live
`list` command displays the display name, session identity, actual path,
category, reason, and provider or AppID when matched. `classify-path` checks a supplied
path and does not resolve a running process's file metadata. Expect
`category=Game` and `provider=Steam` for matched games. An explicit override
shows the override reason. Diagnostics may contain personal paths. Redact
them before sharing.

In the Full Mixer, confirm that FPS Chess displays as **FPS Chess** while
playing audio. To check a category override, use a test profile or record
the current category first. The card should keep the clean title after
reassignment and after restoring automatic classification.
