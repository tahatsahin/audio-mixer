# Application classification

AudioMix checks user overrides first, then the
[built-in executable rules](../src/AudioMix.Application/ClassificationRules.json).
For an unknown executable it checks classification providers and the file
version's original executable name against the built-in rules. Arbitrary
product and display-name words are not classification signals. Windows system
sounds default to System. The final fallback is Other.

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

The application composition root can supply additional
`IApplicationCategoryProvider` implementations. Providers receive platform-neutral
metadata and run after explicit overrides and built-in executable rules. A
future installed-game provider can use this contract without UI changes.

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
