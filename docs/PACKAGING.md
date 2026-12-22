# Packaging AudioMix

## Windows targets

| Target | Release qualification |
| --- | --- |
| Windows 11 x64, Microsoft-supported editions and versions | Primary release target. Use the x64 ZIP. |
| Windows 11 ARM64, Microsoft-supported editions and versions | Native ARM64 ZIP can be built. Qualify on an ARM64 machine before listing it as tested. |
| Windows 10, Windows Server, x86, and non-Windows systems | Outside the 1.0 release test matrix. .NET support for specific editions does not establish AudioMix support. |

The release matrix is narrower than the runtime matrix. The application
needs a desktop session, Windows Audio, and an available playback endpoint
to exercise mixer controls. [Supported .NET 10 platforms](https://github.com/dotnet/core/blob/main/release-notes/10.0/supported-os.md)

## Create a ZIP

From the repository root:

```powershell
.\scripts\Package-Release.ps1 -Runtime win-x64
.\scripts\Package-Release.ps1 -Runtime win-arm64
```

The script writes `artifacts/release/AudioMix-1.0.0-win-x64-self-contained.zip`
or its ARM64 counterpart and a matching `.zip.sha256` file. The archives
include Windows Desktop and .NET runtime files for their architecture.
Select the architecture that matches the target computer. The self-contained
runtime is serviced by rebuilding and distributing the package with a
patched .NET SDK, so rebuild when Microsoft ships relevant fixes.
[.NET publishing and deployment modes](https://learn.microsoft.com/dotnet/core/deploying/)

To create a smaller download for computers that already have a matching
.NET 10 Windows Desktop Runtime, use `-FrameworkDependent`. The desktop
runtime includes WPF and Windows Forms. The base .NET Runtime alone does
not satisfy this build.

```powershell
.\scripts\Package-Release.ps1 -Runtime win-x64 -FrameworkDependent
.\scripts\Package-Release.ps1 -Runtime win-x64 -Version 1.0.1
```

The ZIP contains the desktop application, runtime dependencies, and upstream
redistribution notices under `licenses/`. The diagnostic console and test
tools are separate from the desktop package. Symbols remain available in
build output. The package uses ordinary untrimmed multi-file publishing for
WPF, JSON serialization, and Windows COM interop.

## Install, upgrade, and uninstall

Extract the entire ZIP into a permanent folder and start `AudioMix.exe`.
The manifest requests the current user's privileges. No installer is shipped.
An unsigned executable may trigger Windows application reputation checks or
an organization policy block.

Settings, overrides, and rolling logs remain under
`%LOCALAPPDATA%\AudioMix`. AudioMix can run without writing to the extracted
folder. To upgrade, exit AudioMix from the tray, extract the new build to a
fresh folder, and start it. Re-enable **Start with Windows** if you move the
executable or upgrade from an older `AudioMix.Desktop.exe` build, so the
current-user Run entry points at the new location. For removal, disable
**Start with Windows**, exit AudioMix, and remove the extracted files.
The per-user preferences are retained. [Settings and storage](settings.md)
