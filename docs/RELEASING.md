# Releasing AudioMix

Use the [release candidate acceptance checklist](RELEASE_CHECKLIST.md) to
record local results, hosted workflow checks, and clean-machine sign-off.

Before pushing the first public tag, complete the clean Windows 11 x64
standard-user checks for both package types, review the
[bundled dependency notices](PACKAGING.md#bundled-license-notices), and
obtain the maintainer's approval to publish. The project license and private
vulnerability reporting channel are maintainer decisions.

## Version and assets

| Metadata | Value |
| --- | --- |
| Release and Settings display version | `1.0.0` |
| Assembly and Windows file version | `1.0.0.0` |
| Informational version | `1.0.0+<Git revision>` from a Git checkout |
| GitHub release tag | `v1.0.0` |
| Self-contained asset | `AudioMix-Portable-1.0.0-win-x64.zip` |
| Installer asset | `AudioMix-Setup-1.0.0-win-x64.exe` |

The [public release workflow](../.github/workflows/release.yml) starts when a
tag matching `v*` is pushed. It accepts `vMAJOR.MINOR.PATCH` and an optional
lowercase `-alpha`, `-beta`, or `-rc` suffix, optionally followed by a
numeric identifier such as `v1.1.0-beta.1`. Numeric components have no
leading zeroes and the three Windows assembly components are limited to
65534. Development tags and build-metadata suffixes are outside the supported
public tag format.

The tag supplies the text version shown in Settings, the installer product
version, and the asset names. The SDK appends the checked-out Git revision
to the informational version. Windows numeric file and assembly versions
use the base version with a fourth component of zero, including prereleases.
The workflow does not edit tracked source. [SDK assembly attributes](https://learn.microsoft.com/dotnet/standard/assembly/set-attributes-project-file)

## Before publishing

1. Confirm the repository owner's intended distribution terms. The repository
   currently has no project license. A public GitHub repository does not
   establish open-source licensing terms. The dependency notices supplied
   in the package apply to those dependencies. [GitHub licensing guidance](https://docs.github.com/en/repositories/managing-your-repositorys-settings-and-features/customizing-your-repository/licensing-a-repository)
2. Use a clean checkout of the intended release commit. Run the
   [Release build, tests and NuGet advisory check](BUILD.md). Review repository
   history and any generated files for credentials before changing repository
   visibility or uploading assets.
3. Package x64 with the chosen patched .NET 10 SDK. Verify both installers
   and ZIP checksums. The current workflow produces unsigned installers.
4. On a clean supported Windows installation, sign in as a standard user,
   extract the self-contained ZIP, and start `AudioMix.exe` without installing
   an SDK or runtime. Verify the icon, Settings version, endpoint discovery,
   audio controls, tray, close-to-tray, explicit exit, and restart persistence.
   Repeat with a read-only application folder and inspect the per-user files.
   Exercise the [Windows testing checklist](TESTING.md).
5. Add the release's version heading and reviewed changes to
   [CHANGELOG.md](../CHANGELOG.md). Commit and push the source and workflow.
   Protect `v*` tags with a GitHub ruleset that restricts creation and
   updates to authorized maintainers. Treat pushing a public tag as approval
   to publish after the automated checks.

## Tag and monitor a release

After clean-machine testing and release approval, check out the exact
release commit and use its approved version tag:

```powershell
$tag = '<approved version tag>'
git status --short
git tag -a $tag -m "AudioMix $tag"
git push origin "refs/tags/$tag"
```

For a prerelease, use a tag such as `v1.1.0-beta.1` or `v1.1.0-rc.1`.
The workflow marks these as prereleases and excludes them from latest stable
release selection. Stable releases use GitHub's version-aware latest
selection. [GitHub Releases API](https://docs.github.com/en/rest/releases/releases)

In GitHub, open **Actions → Public release**, select the run for the tag, and
inspect the build and publishing jobs. The build job uploads the qualified
assets and TRX results. The publishing job checks the remote tag, creates a
draft, uploads the installer, ZIP, `SHA256SUMS.txt`, and
`build-metadata.json`, then verifies the remote asset sizes and SHA-256
digests before publishing. Release notes combine the matching changelog
section, GitHub-generated notes, and the previous published release
comparison when available.

If a build, test, or verification step fails before draft creation, resolve
the cause and rerun. If a publishing failure leaves a draft, inspect it and
confirm it is unpublished. Remove that failed draft in GitHub before
rerunning; the workflow stops on any existing release for the tag. A published
release must keep its original binaries and tag. Use a new version for a
correction.

## Verify downloads

Download and place the installer and portable ZIP beside `SHA256SUMS.txt`:

```powershell
Get-Content SHA256SUMS.txt | ForEach-Object {
    $expected, $file = $_ -split '  ', 2
    if ((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $expected) {
        throw "Checksum mismatch: $file"
    }
}
```

`build-metadata.json` identifies the tag and source commit. To produce
local assets without publishing or creating a tag, run
`scripts/package-release.ps1 -Tag v1.1.0-beta.1 -CompilerPath $iscc`
from the intended checkout. Use the existing [packaging guide](PACKAGING.md)
to locate or provision the pinned compiler.

## Readiness findings

| Area | Finding |
| --- | --- |
| Build and dependencies | The .NET 10 Release build completed with zero warnings and all 137 tests passed. NuGet reported no known vulnerabilities in the restored direct and transitive packages at the time checked. |
| Clean Windows prerequisites | The portable x64 ZIP includes the desktop runtime. Clean-machine startup under a standard user remains a release check. |
| Metadata and privilege | The app host is `AudioMix.exe` and uses the AudioMix icon, file description, and build version. It embeds `asInvoker`, `uiAccess=false`, and PerMonitorV2 DPI settings. |
| Storage and startup | The app writes settings and logs under `%LOCALAPPDATA%\AudioMix`. Startup registration is opt-in under the current user's registry hive. No settings schema migration is required. |
| Debug and configuration audit | No debug-only application behavior or machine-specific defaults were found in production source. The diagnostic console and loose symbols are excluded from the desktop ZIP. Production logging and the documented meter-rate argument remain available. |
| Repository scanning | A filename and credential-pattern scan of the working tree and locally reachable history found no likely secrets. The scan does not cover material outside the checkout or every possible credential format. |
| Public distribution | Owner-approved distribution terms and a clean Windows x64 smoke test remain pending. The candidate is unsigned. |
