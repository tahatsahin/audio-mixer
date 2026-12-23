# AudioMix release candidate acceptance

## Current release

[AudioMix 1.0.1](https://github.com/tahatsahin/audio-mixer/releases/tag/v1.0.1)
is the latest stable release. Its GitHub release workflow passed build, tests,
packaging, and asset verification. The local Release run passed 139 tests.
Keep using the manual checklist below for live audio and clean-machine tests.

## Historical audit results

The following results are for **1.0.0-rc.1**, built from `f3b656e` with
.NET SDK 10.0.405 and Inno Setup 6.7.4.

| Area | Evidence |
| --- | --- |
| Build and tests | Release succeeded with zero warnings and errors. All 137 tests passed with zero skipped. TRX is under `artifacts/release-candidate/results/`. |
| Audio and ChatMix | Read-only Core Audio diagnostics on the development machine reported 15 render endpoints and three active playback choices. Tests cover balance, base volume drift, master independence, mute, session lifecycle, and external edits. Live writes and audible gain still need acceptance. |
| Quick Mixer, settings, and shutdown | Reviewed shared mixer ownership, tray handlers, debounced persistence, and normal-exit cleanup. Tests cover persistence and exit policies. Prior isolated Windows probes exercised popup input and shared UI bindings. Recheck real Explorer tray input, restart persistence, and exit against the candidate. |
| Portable payload | Self-contained Windows x64 ZIP extracted 476 validated files, including CoreCLR, WPF, NAudio, and six dependency notices. Extracted AudioMix initialized its WPF resources and exited successfully in package verification mode. This mode bypasses live audio and preferences. |
| Installer and metadata | Inno Setup generated the installer from the validated publish folder. Both executables reported AudioMix version metadata and had associated icons. Numeric file version is `1.0.0.0`. Setup reports `1.0.0-rc.1`, and the app informational version adds the source commit. Both executables are unsigned. |
| Package integrity | Independently recomputed both SHA-256 values and matched `SHA256SUMS.txt`. The package validator and an extra payload check found no settings, logs, debug symbols, source files, or common local secret file types. |
| Installer lifecycle | Reviewed per-user install location and registration, manifest `asInvoker`, installer `PrivilegesRequired=lowest`, stable application ID, Start shortcut, and targeted HKCU startup cleanup. The earlier non-elevated installer smoke run verified fresh install, upgrade, uninstall, reinstall, preference preservation, and mutex blocking. The current candidate was compiled and inspected. Its installer lifecycle still needs clean-machine acceptance. |

## CI/CD audit

All three workflows passed local `actionlint`. CI targets pull requests and
pushes to `main`; development packaging targets pushes to `main` and manual
dispatch. Both use a Windows runner, the SDK selected by `global.json`, and
read-only repository permissions. External actions are pinned to full commit
SHAs, and checkout disables credential persistence. The local development
packager produced the `1.0.0-dev.1.1` ZIP and installer, verified the ZIP
inventory, and smoke-launched the extracted application.

The public workflow triggers on pushed `v*` tags and validates supported
versions and the tagged checkout. The local release packager marked the RC
as a prerelease and rejected `v1.00.0`. The workflow gates publishing on
successful build, tests, and packaging. Only the publishing job has write
access. It checks hashes before upload, checks remote asset size and digest
while the release is a draft, and refuses an existing release for the tag.
An offline invocation validated the candidate's metadata and assets and
stopped at the missing GitHub context check before any API calls.
Hosted triggers, artifact transfers, and GitHub release API behavior remain
unverified in this audit.

The installation, packaging, build, and release guides were checked against
the current installer and workflows. Use [installation troubleshooting](INSTALLATION.md),
[CI failure guidance](BUILD.md#github-actions-ci), and
[release recovery and checksum verification](RELEASING.md).

## Local assets

The files are under `artifacts/release-candidate/packages/`.

- `AudioMix-Setup-1.0.0-rc.1-win-x64.exe`
- `AudioMix-Portable-1.0.0-rc.1-win-x64.zip`
- `SHA256SUMS.txt`
- `build-metadata.json`

Reproduce the candidate from its source checkout with the documented SDK and
pinned compiler. Run from the repository root.

```powershell
dotnet build AudioMix.slnx -c Release -p:Version=1.0.0-rc.1
dotnet test AudioMix.slnx -c Release --no-build
./scripts/package-release.ps1 -Tag v1.0.0-rc.1 -OutputDirectory artifacts/release-candidate -CompilerPath $iscc
```

Set `$iscc` to the verified Inno Setup 6.7.4 compiler path. See
[packaging prerequisites](PACKAGING.md).

## Manual release acceptance

Record the Windows build, package hashes, user account type, endpoints tested,
and results. Use a disposable Windows 11 x64 VM or machine and a standard
user account. Preserve the starting levels on a disposable audio session.

- [ ] With no SDK or .NET Desktop Runtime installed separately, verify both
  hashes, launch the extracted ZIP normally, and confirm the RC version and
  icon. Repeat from a read-only application folder.
- [ ] Fresh-install under the standard account. Verify no elevation prompt,
  the per-user location, one Start shortcut, the optional desktop shortcut,
  one Installed Apps entry, and no new startup registration by default.
  Record SmartScreen or organizational policy behavior.
- [ ] Play audio in test apps assigned to Game and Chat and in a third
  category. Check per-app and category mute and volume, Windows Volume Mixer
  edits, physical master independence, and session discovery. In the
  1.0.0-rc.1 candidate, left favors Chat and right favors Game.
  In the current Full and Quick Mixers, left favors Game and right favors
  Chat. In both layouts, the center leaves both
  unattenuated, and repeated adjustments leave base levels intact.
- [ ] Check default endpoint following, explicit device selection without
  changing the Windows default, device disconnect/reconnect, and sleep/resume.
- [ ] Use the real tray icon to open the Quick Mixer. Check Escape, outside
  click, repeated right-click, slider drag, shared mixer values, and
  close-to-tray. Test the overflow area and mixed DPI where available.
- [ ] Restart after changing mixer values, classification, and device
  preferences. Exercise each documented exit policy and a last-moment
  external volume edit. Check that explicit exit clears the tray icon and
  permits relaunch. Check Windows sign-out or shutdown separately.
- [ ] With a running AudioMix instance, confirm upgrade and uninstall ask for
  a normal exit. Cancel once and verify mixing continues. Exit via the tray,
  upgrade over a prior build, and confirm settings, overrides, and startup
  preference survive. Verify uninstall removes its files and shortcuts and
  only its own startup registration. Reinstall and check preferences return.
- [ ] With owner approval, align the default branch and workflow filters.
  Verify a hosted pull request CI run, a branch push CI and development
  package run, and a manual package dispatch. Inspect TRX and test failure
  gating. Exercise the tag workflow in an isolated test repository if the
  owner wants a hosted rehearsal before public release.
- [ ] Confirm intended project distribution terms, Inno Setup compiler terms,
  suitability of unsigned downloads, and private vulnerability reporting.
  Obtain explicit approval before pushing any public version tag.

## Release limits

- GitHub uses protected `main` as the default branch. The public workflow has
  run successfully for 1.0.0 and 1.0.1.
- Record clean Windows installer and portable qualification, live audio and
  shell acceptance, and release approval for each future candidate.
- Review the project's distribution terms and unsigned package policy before
  publishing. AudioMix supports the Windows 11 x64 package target and
  monitors one playback endpoint at a time. Hardware behavior cannot be
  inferred from an Actions runner or a WPF launch smoke test.
