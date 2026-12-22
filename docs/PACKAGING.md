# Packaging AudioMix

## Bundled license notices

The portable ZIP and installer carry the same self-contained application
payload. Keep the following upstream notices in both distributions.
The same folder includes the project's MIT license as `AudioMix-LICENSE.txt`.

| Bundled dependency | Files in the application's `licenses/` folder |
| --- | --- |
| CommunityToolkit.Mvvm 8.4.0 | `CommunityToolkit.Mvvm-LICENSE.md`, `CommunityToolkit.Mvvm-ThirdPartyNotices.txt` |
| NAudio 2.2.1 and component packages | `NAudio-LICENSE.txt` |
| .NET runtime | `Microsoft.NETCore.App-LICENSE.TXT`, `Microsoft.NETCore.App-THIRD-PARTY-NOTICES.TXT` |
| Windows Desktop runtime | `Microsoft.WindowsDesktop.App-LICENSE` |

Retain the upstream copyright and license text and the included third-party
notices. The portable verifier requires these files and Inno Setup installs
the verified publish payload. Review the notice inventory when runtime or
package versions change. The Inno Setup compiler is a build tool whose use
is governed by its own terms. [Inno Setup downloads and licensing](https://jrsoftware.org/isdl.php)

## Windows targets

| Target | Release qualification |
| --- | --- |
| Windows 11 x64, Microsoft-supported editions and versions | Primary release target. Use the x64 ZIP. |
| Windows 10, Windows Server, ARM64, x86, and non-Windows systems | Outside the current portable release matrix. |

The release matrix is narrower than the runtime matrix. The application
needs a desktop session, Windows Audio, and an available playback endpoint
to exercise mixer controls. [Supported .NET 10 platforms](https://github.com/dotnet/core/blob/main/release-notes/10.0/supported-os.md)

## Publish, package and verify

Use PowerShell on a Windows machine or GitHub Actions runner with the .NET
10 SDK. Run from the repository root:

```powershell
$version = '1.0.0'
$output = 'artifacts'
.\scripts\publish.ps1 -Version $version -OutputDirectory $output
.\scripts\package.ps1 -Version $version -OutputDirectory $output
.\scripts\verify-package.ps1 -Version $version -OutputDirectory $output
```

The output directory defaults to `artifacts` and relative paths are resolved
from the calling directory. Publish writes a fresh Release payload to
`artifacts/publish/win-x64`. It replaces only that generated folder and
refuses to replace a nonempty directory without a portable manifest. Package
writes `artifacts/packages/AudioMix-Portable-1.0.0-win-x64.zip` and its
SHA-256 sidecar. Different release versions can coexist in `packages`.

The ZIP bundles the .NET Windows Desktop runtime and dependencies. End
users only need supported Windows x64, with no SDK, Visual Studio, developer
tools, or separate runtime installer. Rebuild and redistribute the package
using a patched SDK when Microsoft ships relevant runtime fixes.
[.NET publishing and deployment modes](https://learn.microsoft.com/dotnet/core/deploying/)

Folder publishing keeps WPF resources, the native host, and runtime
dependencies in the SDK's supported layout. Single-file compatibility has
not been qualified for the COM interop or native loading paths. Single-file
bundling, trimming, ReadyToRun compilation of app code, and Native AOT are
disabled by the publish script.

The package builder uses deterministic file order and fixed ZIP timestamps.
For byte-for-byte reproduction, build the same Git commit and version with
the same SDK, runtime packs, NuGet inputs, and PowerShell compression
runtime. Git sets LF line endings for clean checkouts and publishing maps
checkout paths to a common compiler path. CI can pin the installed SDK to
the desired .NET 10 patch and pass the same `-Version` to each script.

Verification checks x64 executable and assembly metadata, the bundled
runtime and dependency graph, redistribution notices, the ZIP checksum,
and per-file hashes. It rejects unexpected files and scans packaged text
for common credential formats. It extracts to a temporary directory and
launches the extracted `AudioMix.exe` in a smoke-test mode that initializes
WPF resources without opening audio sessions or reading user settings.
Use `-SkipLaunch` to verify only the archive. A passing smoke test on a
developer machine does not replace a clean Windows standard-user test.

The 1.0.0 validation used .NET SDK 10.0.405 and Windows PowerShell. Two
fresh local checkouts with the same source produced byte-identical ZIPs.
The verifier extracted 476 files and successfully ran the smoke launch.
The package builder rejected an injected `settings.json`.

## Build the Inno Setup installer

Install **Inno Setup 6.7.4** for the build machine. The AudioMix package uses
the same validated x64 publish directory as the portable ZIP.

```powershell
.\scripts\publish.ps1 -Version 1.0.0
.\scripts\package.ps1 -Version 1.0.0 -IncludeInstaller -CompilerPath $iscc
# Build the installer alone from the existing publish directory
.\scripts\build-installer.ps1 -Version 1.0.0 -CompilerPath $iscc
```

Set `$iscc` to the verified compiler's `ISCC.exe` path or place the compiler
on PATH and omit `-CompilerPath`. The output is
`artifacts/packages/AudioMix-Setup-1.0.0-win-x64.exe` and its SHA-256 sidecar.
Use `-PublishedDirectory` and `-InstallerOutputDirectory` on
`build-installer.ps1` for custom locations. The Inno script accepts the
`AppVersion`, `PublishedDir`, `InstallerOutputDir`, and `TargetArchitecture`
preprocessor definitions.

For CI, provision the pinned
[official Inno Setup 6.7.4 asset](https://github.com/jrsoftware/issrc/releases/tag/is-6_7_4).
Verify SHA-256 `a549929319f9120716677c685535ca4671e4b937b5fdc87e2585f32d8eb30e8c`
and its valid Pyrsys B.V. Authenticode signature before running it. Check the
compiler vendor's licensing terms for the intended use.
[Vendor verification instructions](https://jrsoftware.org/inno-setup/downloads/verify)

The initial build is unsigned. Future signing can use Inno Setup's
`SignTool` integration for Setup and Uninstall. Compute release checksums
after signing. [Inno Setup signing documentation](https://jrsoftware.org/inno-setup/documentation/topic_setup_signtool.htm)

See [Installation](INSTALLATION.md) for user instructions, SmartScreen, and
the Windows verification checklist.

## Download development builds from GitHub Actions

The [Development packages workflow](../.github/workflows/package.yml) runs
on pushes to `main` and supports manual dispatch. The repository currently
tracks `master`. Automatic runs require pushes to `main`, and the workflow
must be on the default branch before GitHub offers manual dispatch.

1. Open the repository's **Actions → Development packages** and choose a
   successful run. To start one, select **Run workflow**, choose the
   source branch, and confirm.
2. Under **Artifacts**, download the `AudioMix-<version>-win-x64` bundle and
   extract it. It contains the portable ZIP, installer EXE, `SHA256SUMS.txt`,
   and `build-metadata.json`. The test results are a separate TRX artifact.
   Both artifacts are retained for 14 days. The workflow uploads artifacts
   to the run without creating a GitHub Release.
3. Use `sourceCommit` in `build-metadata.json` to identify the exact Git
   revision. It matches the commit appended to the executable's informational
   version. Development versions use `MAJOR.MINOR.PATCH-dev.RUN.ATTEMPT`,
   such as `1.0.0-dev.42.2`. Windows numeric file and assembly versions use
   the four-part base version, such as `1.0.0.0`. The development installer
   uses the same per-user install location and App ID as the stable installer.
4. In the directory containing the extracted artifacts, verify both files:

```powershell
Get-Content SHA256SUMS.txt | ForEach-Object {
    $expected, $file = $_ -split '  ', 2
    if ((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $expected) {
        throw "Checksum mismatch: $file"
    }
}
```

For a local equivalent, run the Release build and tests in [BUILD.md](BUILD.md),
then use the development packaging scripts from the repository root:

```powershell
$iscc = .\scripts\install-inno-compiler.ps1 -OutputDirectory artifacts/tools
.\scripts\package-development.ps1 -RunNumber 42 -RunAttempt 2 -CompilerPath $iscc
```

You can pass an existing verified Inno Setup 6.7.4 compiler in place of
installing it. The script reuses the x64 publish, package, and verification
commands, including the portable executable smoke launch. Live audio,
interactive installer behavior and clean Windows tests remain separate.

## Use the portable ZIP

Extract the entire ZIP into a permanent folder and start `AudioMix.exe`.
The manifest requests the current user's privileges.
An unsigned executable may trigger Windows application reputation checks or
an organization policy block.

The portable ZIP uses the existing per-user storage. Settings, overrides, and rolling logs remain under
`%LOCALAPPDATA%\AudioMix`. AudioMix can run without writing to the extracted
folder. To upgrade, exit AudioMix from the tray, extract the new build to a
fresh folder, and start it. Re-enable **Start with Windows** if you move the
executable or upgrade from an older `AudioMix.Desktop.exe` build, so the
current-user Run entry points at the new location. For removal, disable
**Start with Windows**, exit AudioMix, and remove the extracted files.
The per-user preferences are retained. [Settings and storage](settings.md)
