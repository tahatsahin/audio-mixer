# Application identity and icons

The Windows adapter captures a process ID for each audio session. It queries the
image path and package identifiers with a limited-information process handle
and reads executable version metadata when the file is accessible. Process name,
executable name, path, product name and description remain attached to the session
snapshot even after the process exits. Elevated privileges are unnecessary.
[QueryFullProcessImageNameW](https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-queryfullprocessimagenamew), [GetApplicationUserModelId](https://learn.microsoft.com/en-us/windows/win32/api/appmodel/nf-appmodel-getapplicationusermodelid)

The mixer groups package app IDs across package version directories. It uses
package family plus executable if an app ID is unavailable, followed by the
executable path, then the normalized filename. Windows System Sounds has its
own identity. Unidentified sessions stay separate. Metadata is resolved at
session registration, so a failed process lookup can leave a fallback for that
session's lifetime. Each underlying audio session retains its own endpoint and
instance ID.

The desktop prefers maintained labels from
[ApplicationNames.json](../src/AudioMix.Application/ApplicationNames.json), then
file description, product name, and process name. Icon extraction uses a captured
package app ID or executable path and no additional process handle. The desktop
tries the available sources from associated sessions and caches successful and
failed extractions, with at most two workers and 128 cached sources. Shell calls
run off the dispatcher with COM initialization. Native icon and Shell item
handles are released after use. [SHGetFileInfoW](https://learn.microsoft.com/en-us/windows/win32/api/shellapi/nf-shellapi-shgetfileinfow)

The audit reproduced successful Chrome and Discord icon loads, so the exact
cause of the earlier intermittent fallback remains unconfirmed. The previous
lookup depended on reopening the first grouped session's PID and did not
explicitly initialize COM. Captured metadata now avoids that late reopen, and
the other sessions can provide alternate sources. System Sounds, inaccessible
applications, and other unknown applications have separate fallback glyphs.

## Manual verification

```powershell
dotnet build AudioMix.slnx
dotnet test AudioMix.slnx --no-build
dotnet run --project src/AudioMix.Diagnostics --no-build -- classify Chrome
dotnet run --project src/AudioMix.Diagnostics --no-build -- list
dotnet run --project src/AudioMix.Desktop --no-build
```

Start playback in Chrome and Discord. Verify friendly names and executable
names in diagnostics and the corresponding real icons in the desktop. Multiple
sessions of the same installed application should share a row. Check System
Sounds, a packaged player, and a process that exits during playback. To test
**Reset to automatic classification**, use an application with a disposable test override, then confirm
the original classification returns when the override is removed. Preserve
any classification overrides you already use.
