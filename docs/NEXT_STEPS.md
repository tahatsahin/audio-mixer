# AudioMix next steps

Installer maintenance and in-app updates are the first two priorities.
Manual mixer profiles follow. See the [roadmap](../ROADMAP.md) for
stabilization work and the [changelog](../CHANGELOG.md) for shipped changes.

## Priority 1 — Repair or uninstall from Setup

- When Setup detects an existing per-user AudioMix installation, offer
  **Repair** and **Uninstall** from the same setup executable. Keep the
  existing fresh install and upgrade flows.
- Repair restores missing or damaged application files and the registered
  Start menu shortcut. Uninstall uses the registered AudioMix uninstaller
  and removes the installation and its shortcuts. Both preserve the user's
  settings, classification overrides, and logs.
- If AudioMix is running, ask the user to exit through the tray. Block
  accidental downgrades and leave an existing installation intact if the
  user cancels.

Test a fresh install, same-version repair with a missing file, uninstall
from both Setup and Windows Settings, and an upgrade from an earlier
release. Check the per-user install location, shortcuts, installed-app
entry, and persistence after reinstalling.

## Priority 2 — Check for and install updates from AudioMix

- Add **Check for updates** in Settings. Compare the installed version with
  the latest stable AudioMix release on GitHub and show the version and
  release notes. Keep prereleases outside the default channel.
- For installer-based copies, offer **Download and install**. Validate
  the Windows x64 release asset against its published SHA-256 checksum
  before offering to run it. Ask for confirmation, then hand off to Setup
  after AudioMix completes its normal exit. Portable copies should offer
  the ZIP and instructions for replacing the extracted folder.
- Make background notifications optional. A proposed default is to show
  an update banner in Settings and offer an opt-in tray notification.
  Keep automatic checks infrequent and remember dismissed versions to
  avoid repeated prompts.

Test update available, already current, offline, cancellation, missing
or invalid assets, and checksum mismatch. Check that the installer can
upgrade a standard-user installation with existing mixer preferences and
that a failed check leaves the mixer usable. Document update checks as
network requests when the feature ships.

## Verify the 1.1.0 changes

- Verify [Steam detection and game titles](https://github.com/tahatsahin/audio-mixer/pull/15).
  Check automatic classification while games are playing audio. Include a
  game in a second library and a game with a user override.
- Recheck [the hover tooltip fix](https://github.com/tahatsahin/audio-mixer/pull/16)
  and [the Windows app name fix](https://github.com/tahatsahin/audio-mixer/pull/17).
  Keep the tooltip checks in both mixers and record the manual Windows
  Settings confirmation for the app name.
- Keep [the NAudio 3 migration](https://github.com/tahatsahin/audio-mixer/pull/7)
  independent. The dependency bump exposed compile errors in the Core Audio
  adapter. A migration needs live session and device testing.

## Manual mixer profiles

### User experience

- **Save current mix**, **Apply**, **Rename**, and **Delete** named profiles
  such as Gaming, Calls, and Late Night.
- Put profile management in the Full Mixer. Put a compact picker and the
  active profile name in Quick Mixer. Both use the same commands and state.
- Save application base volumes and mutes, category volumes and mutes, and
  ChatMix balance. Keep physical endpoint master volume, device selection,
  classification overrides, and global shortcuts in their existing settings.
- Start upgraded installs with their existing mix and an empty profile list.
  Leave the mix playing when a saved profile is renamed or deleted.
- Treat a saved profile as a snapshot. Later slider edits affect the current
  mix. Saving over a profile should be a deliberate action.

### Implementation order

1. Define the profile model using the existing stable application identities
   and persisted mixer base values. Add backward-compatible load and save
   using the existing per-user persistence.
2. Apply a profile through one mixer operation and publish one updated
   snapshot to both windows. Keep saved values for apps that are currently
   closed so their later sessions receive the selected mix.
3. Add Full Mixer management, then the tray picker. Expose active profile
   status and whether current mixer settings differ from the saved profile.
4. Verify the behavior with a saved mix and two real playback apps. Keep
   automatic switching for a subsequent change.

### Acceptance checks

- Switch between two profiles repeatedly. Base volumes, mute states, and
  ChatMix return to the saved values without drift.
- Verify that both mixer windows show the same state and that a session
  created after the switch gets its profile settings.
- Restart AudioMix and confirm that profiles and the current mix survive.
  Verify that a legacy settings file opens with all its original preferences.
- Test external Windows volume edits after applying a profile, including
  immediately before exit. Physical master volume remains independent.

Individual features and their acceptance criteria belong in [GitHub Issues](https://github.com/tahatsahin/audio-mixer/issues).

## Release boundaries

- Use patch releases for verified fixes. Keep manual profiles small enough
  to test and ship independently of switching rules and audio infrastructure work.
- Keep profiles, classifier providers, and endpoint changes in focused PRs.
  Use the [test checklist](TESTING.md) and add fixtures for persistence,
  session churn, and reconnect scenarios where applicable.
- Continue using documented Windows APIs and local metadata. Virtual audio
  drivers, audio routing, capture, equalization, and game overlays stay
  outside this plan.
