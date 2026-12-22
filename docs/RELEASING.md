# Releasing AudioMix

## 1.0.0 release candidate

| Metadata | Value |
| --- | --- |
| Release and Settings display version | `1.0.0` |
| Assembly and Windows file version | `1.0.0.0` |
| Informational version | `1.0.0+<Git revision>` from a Git checkout |
| GitHub release tag | `v1.0.0` |
| Self-contained asset | `AudioMix-1.0.0-<RID>-self-contained.zip` |

Set `Version` once for both the CI build and the packaging script. The script
checks the version embedded in `AudioMix.exe` and prints the corresponding
GitHub tag. If an installer is introduced, set its product version to the
same three-part version and name it with the same version and architecture.
The current release uses ZIP packages.

## Before publishing

1. Confirm the repository owner's intended distribution terms. The repository
   currently has no project license. A public GitHub repository does not
   establish open-source licensing terms. The dependency notices supplied
   in the package apply to those dependencies. [GitHub licensing guidance](https://docs.github.com/en/repositories/managing-your-repositorys-settings-and-features/customizing-your-repository/licensing-a-repository)
2. Use a clean checkout of the intended release commit. Run the
   [Release build, tests and NuGet advisory check](BUILD.md). Review repository
   history and any generated files for credentials before changing repository
   visibility or uploading assets.
3. Package x64 with the latest patched .NET 10 SDK. Build ARM64 separately
   and hold the ARM64 asset until it runs on ARM64. Verify the SHA-256 files
   against the ZIPs. If signing is available, sign the executable before
   producing the final ZIP and checksum.
4. On a clean supported Windows installation, sign in as a standard user,
   extract the self-contained ZIP, and start `AudioMix.exe` without installing
   an SDK or runtime. Verify the icon, Settings version, endpoint discovery,
   audio controls, tray, close-to-tray, explicit exit, and restart persistence.
   Repeat with a read-only application folder and inspect the per-user files.
   Exercise the [Windows testing checklist](TESTING.md).
5. After release approval, tag the exact checked-out commit and use
   `v1.0.0` for the GitHub release. Attach the qualified ZIP and checksum
   for each listed architecture. Use the [changelog](../CHANGELOG.md) for
   release notes and state any signing or support limitations.

The current candidate archives are local validation outputs. Rebuild public
assets after the release commit exists so the embedded Git revision identifies
the exact source. No tag or public release has been created.

## Readiness findings

| Area | Finding |
| --- | --- |
| Build and dependencies | The .NET 10 Release build completed with zero warnings and all 137 tests passed. NuGet reported no known vulnerabilities in the restored direct and transitive packages at the time checked. |
| Clean Windows prerequisites | The self-contained ZIP includes the matching desktop runtime and has no separate .NET installer prerequisite. The framework-dependent ZIP requires the .NET 10 Windows Desktop Runtime. Clean-machine startup under a standard user remains a release check. |
| Metadata and privilege | The app host is `AudioMix.exe` and uses the AudioMix icon, file description, and build version. It embeds `asInvoker`, `uiAccess=false`, and PerMonitorV2 DPI settings. |
| Storage and startup | The app writes settings and logs under `%LOCALAPPDATA%\AudioMix`. Startup registration is opt-in under the current user's registry hive. No settings schema migration is required. |
| Debug and configuration audit | No debug-only application behavior or machine-specific defaults were found in production source. The diagnostic console and loose symbols are excluded from the desktop ZIP. Production logging and the documented meter-rate argument remain available. |
| Repository scanning | A filename and credential-pattern scan of the working tree and locally reachable history found no likely secrets. The scan does not cover material outside the checkout or every possible credential format. |
| Public distribution | Owner-approved distribution terms and a clean Windows x64 smoke test remain pending. ARM64 is built and packaged but needs execution on ARM64. The candidates are unsigned. |
