# Application identity and icons

The Windows adapter captures a process ID for each audio session. It queries the
image path and package identifiers with a limited-information process handle
and reads executable version metadata when the file is accessible. Process name,
executable name, path, product name and description remain attached to the session
snapshot even after the process exits. Elevated privileges are unnecessary.
[QueryFullProcessImageNameW](https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-queryfullprocessimagenamew), [GetApplicationUserModelId](https://learn.microsoft.com/en-us/windows/win32/api/appmodel/nf-appmodel-getapplicationusermodelid)

The mixer groups package app IDs across package version directories. It uses
package family plus executable if an app ID is unavailable, followed by the
executable path, then the normalized filename. For the versioned layout
`<App>\app-<numeric version>\<App>.exe`, identity uses the installation
root plus executable name. AudioMix keeps the real executable path for
diagnostics and icon extraction. The mixer reuses existing settings for the
current version or the latest saved version in the same root when first
encountering the stable key. Windows System Sounds has its
own identity. Unidentified sessions stay separate. Metadata is resolved at
session registration, so a failed process lookup can leave a fallback for that
session's lifetime. Each underlying audio session retains its own endpoint and
instance ID.

The desktop prefers maintained labels from
[ApplicationNames.json](../src/AudioMix.Application/ApplicationNames.json), then
file description, product name, and process name. Processes using the same
Electron executable retain their existing shared application identity. Installed
Steam WebHelper images in recognized Steam CEF directories can borrow the
co-installed Steam executable icon when both programs' version metadata agrees
with the known Valve executables. The helper keeps its own audio identity and
classification key. Steam-launched games continue to classify independently.
The resolver does not enumerate processes or walk parent chains.

The icon loader tries the package app item, the main executable's embedded
icon, a matching Start menu or desktop shortcut icon, a session-provided icon,
and the helper executable's icon when applicable. Shortcut fallback is bounded
and requires a matching executable target. Launcher shortcuts that target a
different executable are skipped. The loader can reuse the last good icon
for an identity in the current run. System Sounds, inaccessible applications,
and other unknown applications have dedicated fallback glyphs.
[ExtractIconExW](https://learn.microsoft.com/en-us/windows/win32/api/shellapi/nf-shellapi-extracticonexw) · [Shell links](https://learn.microsoft.com/en-us/windows/win32/shell/links) · [Audio session icon paths](https://learn.microsoft.com/en-us/windows/win32/api/audiopolicy/nf-audiopolicy-iaudiosessioncontrol-geticonpath)

Icon work runs off the dispatcher with at most two concurrent extractions.
The process-local icon caches each hold at most 128 entries. A failed
lookup without a reusable bitmap can be retried after 30 seconds when the
session snapshot changes. The executable metadata cache holds up to 256
paths and refreshes entries on demand after a minute. Native icon handles,
Shell item IDs, and shortcut COM references are released. Resolved bitmap
data is frozen before use in WPF. Failed lookups are written to the rotating
`AudioMix.log` shown in Settings → Diagnostics.

A Windows probe returned real icon bitmaps for the installed Chrome, Discord,
Steam and Steam WebHelper with both the previous and current loaders. The
exact trigger for the reported generic icons remains unconfirmed. The previous
loader accepted the shell's default executable icon as a successful lookup,
ignored session and shortcut icon sources, and remembered misses for the
lifetime of the application row. The revised loader requires an embedded
resource for executable icons and can try the additional sources above.

## Manual verification

```powershell
dotnet build AudioMix.slnx
dotnet test AudioMix.slnx --no-build
dotnet run --project src/AudioMix.Diagnostics --no-build -- classify Chrome
dotnet run --project src/AudioMix.Diagnostics --no-build -- list
dotnet run --project src/AudioMix.Desktop --no-build
```

Start playback in Chrome, Discord, and Steam (including a Steam Store video).
Verify friendly names and executable
names in diagnostics and the corresponding real icons in the desktop. Multiple
sessions of the same installed application should share a row. Check System
Sounds, a packaged player, and a process that exits during playback. To test
**Reset to automatic classification**, use an application with a disposable test override, then confirm
the original classification returns when the override is removed. Preserve
any classification overrides you already use. Check that a Steam-launched
game appears on its own and that a Discord update preserves its base level
and mute. The packaged app, shortcut and session-icon fallback branches
still need end-to-end Windows checks.
