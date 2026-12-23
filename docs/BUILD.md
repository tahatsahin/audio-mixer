# Building AudioMix

## Requirements

Build on Windows with the .NET 10 SDK. `global.json` selects a supported
.NET 10 SDK feature band starting at 10.0.100. Restore requires access to the
configured NuGet feeds or a populated package cache.

The desktop and Windows audio projects target `net10.0-windows`. The desktop
uses WPF and Windows Forms for its notification icon. Core, Application and
Tests target .NET 10 without a Windows framework reference. Diagnostics is a
separate Windows console project. [Architecture](architecture.md)

| Dependency | Use |
| --- | --- |
| NAudio 2.2.1 and its component packages | Windows Core Audio adapter |
| CommunityToolkit.Mvvm 8.4.2 | Desktop view models and commands |
| Microsoft.NET.Test.Sdk 18.13.0, xUnit 2.9.3, xUnit VS runner 4.0.2 | Automated tests |
| Windows Core Audio, Shell, USER32 and DWM | Windows audio controls, icon lookup, tray placement and window chrome |

No separate audio driver, hardware-specific SDK or administrator privilege is
required to build or run the application under normal Windows policies.

## Release build and tests

From the repository root in PowerShell:

```powershell
dotnet --version
dotnet restore AudioMix.slnx
dotnet build AudioMix.slnx -c Release --no-restore
dotnet test AudioMix.slnx -c Release --no-build
dotnet list AudioMix.slnx package --vulnerable --include-transitive --no-restore
dotnet run --project src/AudioMix.Desktop -c Release --no-build
```

The executable is `src/AudioMix.Desktop/bin/Release/net10.0-windows/AudioMix.exe`.
This ordinary build uses the installed .NET 10 **Windows Desktop Runtime**.
Use the [packaging guide](PACKAGING.md) to create a self-contained download.

## GitHub Actions CI

The [CI workflow](../.github/workflows/ci.yml) runs on pushes to `main`,
pull requests targeting `main`, and manual dispatch. The default branch
is `main`.

**Windows Release build and tests** is the required check to select after
the first successful run. Configure a branch protection rule or ruleset for
`main` that requires pull requests, a passing check, and up-to-date branches
before merging. Disable force pushes and deletion. These are recommended
repository settings. [GitHub branch protection](https://docs.github.com/en/repositories/configuring-branches-and-merges-in-your-repository/managing-protected-branches/about-protected-branches)

The Windows runner reads `global.json`, caches NuGet packages and restores
the solution on every run. It builds Release once and tests that output.
To reproduce those steps locally:

```powershell
dotnet --info
dotnet restore AudioMix.slnx
dotnet build AudioMix.slnx -c Release --no-restore
dotnet test AudioMix.slnx -c Release --no-build --no-restore --results-directory artifacts/ci/results --logger "trx;LogFilePrefix=AudioMix"
```

The workflow summary shows test counts. Download the `windows-ci-results`
artifact for TRX results and the SDK, restore, build, and test logs generated
before a failure. For SDK or restore failures, compare `dotnet-info.log` with
`global.json` and check NuGet feed access. For build failures, inspect
`build.log` before rerunning tests. For test failures, inspect the TRX and
`test.log`; run the failed case locally with `dotnet test --filter` if needed.

The Core and Application xUnit project uses fake audio adapters. The Windows
desktop test project checks the rendered ChatMix track in both WPF windows.
Windows Core Audio device behavior, tray input, hardware playback, and
installer behavior still require the [manual Windows checklist](TESTING.md).

Dependabot checks NuGet packages and GitHub Actions weekly. Review each
dependency update with the Release build and test commands above. For
runtime dependency updates, also validate the portable and installer
payloads against the [bundled notice inventory](PACKAGING.md#bundled-license-notices).

## Versioning

`Directory.Build.props` contains the default Semantic Version, **1.1.0**.
Override it in CI with the MSBuild `Version` property:

```powershell
dotnet build AudioMix.slnx -c Release -p:Version=1.1.0
dotnet test AudioMix.slnx -c Release --no-build
```

The SDK generates the four-part assembly and file versions from the
three-part release version. Settings diagnostics show the three-part
version. The informational version embeds the Git revision when Source
Link can resolve it. CI can supply `-p:SourceRevisionId=<commit>` when
building from an exported source tree. The Win32 manifest also declares a
stable side-by-side application identity. [SDK assembly attributes](https://learn.microsoft.com/dotnet/standard/assembly/set-attributes-project-file)

The desktop executable uses **AudioMix** for both its product name and
Windows file description. After a Release build, open **Properties →
Details** on `AudioMix.exe` to verify both fields. To check the taskbar
settings label, exit the old instance and launch the updated executable.
