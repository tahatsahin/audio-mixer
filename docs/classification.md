# Application classification

AudioMix supports Game, Chat, Media, System, and Other. User overrides take
priority. The Windows system-sounds session defaults to System. AudioMix then
checks the [built-in rules](../src/AudioMix.Application/ClassificationRules.json).
Unmatched or unresolved executables default to Other.

Rules match an exact executable filename, including `.exe`, using ordinal
case-insensitive comparison. Sessions with the same executable get the same
category across process IDs and playback devices. Each session still has its
own identity for volume and mute. Two unrelated programs with the same filename
share a category under this scheme.

Overrides are stored in
`%LOCALAPPDATA%\AudioMix\classification-overrides.json`. The file is a JSON
object with executable filenames as keys and category names as string values.
A missing file means there are no overrides. Invalid JSON, unsupported category
names, and duplicate filenames are reported and preserved for correction.
Audio diagnostics still display sessions and allow controls when preferences
cannot be read. If another AudioMix process is saving preferences, retry the
override command once that save completes.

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
