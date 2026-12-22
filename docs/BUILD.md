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
| CommunityToolkit.Mvvm 8.4.0 | Desktop view models and commands |
| Microsoft.NET.Test.Sdk 17.14.1, xUnit 2.9.3, xUnit VS runner 3.1.4 | Automated tests |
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

## Versioning

`Directory.Build.props` contains the default Semantic Version, **1.0.0**.
Override it in CI with the MSBuild `Version` property:

```powershell
dotnet build AudioMix.slnx -c Release -p:Version=1.0.0
dotnet test AudioMix.slnx -c Release --no-build
```

The SDK generates the four-part assembly and file versions from the
three-part release version. Settings diagnostics show the three-part
version. The informational version embeds the Git revision when Source
Link can resolve it. CI can supply `-p:SourceRevisionId=<commit>` when
building from an exported source tree. The Win32 manifest also declares a
stable side-by-side application identity. [SDK assembly attributes](https://learn.microsoft.com/dotnet/standard/assembly/set-attributes-project-file)
