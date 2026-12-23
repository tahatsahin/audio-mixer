# AudioMix next steps

The proposed next feature is **manual mixer profiles**. A user should be
able to save a gaming setup, switch to a calls setup, and return to the
original mix from the tray. This can be the focus of a future minor release.
The sequencing below is a proposal. See the [roadmap](ROADMAP.md) for the
existing stabilization work and the [changelog](../CHANGELOG.md) for shipped
changes.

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

## After manual profiles

| Priority | Feature | Proposed scope and acceptance |
| --- | --- | --- |
| Next | Automatic profile switching | Start with opt-in rules for a selected app becoming active or a selected headset connecting. Show what triggered the switch. Define precedence when two rules match, add a per-session pause, and verify that app churn or reconnect bursts cannot cause rapid switches. |
| Next | Classification transparency | Show the current category reason in application details and provide a direct route to reassign or reset. If a game stays in Other, users should be able to tell whether an override, unavailable executable path, or missing provider match explains it. |
| Next | Settings backup and restore | Export mixer profiles, saved levels, and classification overrides to a user-selected file. Validate reimports, preview affected settings, and keep the original preferences recoverable when an import fails. |
| Later | Additional game stores | After Steam has been verified, add one provider based on user demand, such as GOG or Epic. Use local install metadata and executable boundaries. Preserve manual overrides and add fixtures for each provider. |
| Later | Mixer accessibility | Review keyboard-only access to app actions and profiles, focus visibility, tooltip readability, and screen reader announcements for category, volume, mute, and ChatMix. Verify at several Windows scaling levels. |
| Later | Multi-endpoint monitoring | Start with an experiment that shows sessions on two selected playback endpoints. Give each endpoint an independent master control and define how to handle the same app playing on both. Test disconnect, reconnect, resume, and cross-endpoint session churn before adding controls to Quick Mixer. Windows retains control of audio routing. |
| As needed | Device recovery and diagnostics | Reproduce reports before changing retry behavior. Expand the copyable diagnostics with the monitored endpoint, session classification reason, and recovery status. Keep private paths easy to redact. |

## Release boundaries

- Use patch releases for verified fixes. Keep manual profiles small enough
  to test and ship independently of switching rules and audio infrastructure work.
- Keep profiles, classifier providers, and endpoint changes in focused PRs.
  Use the [test checklist](TESTING.md) and add fixtures for persistence,
  session churn, and reconnect scenarios where applicable.
- Continue using documented Windows APIs and local metadata. Virtual audio
  drivers, audio routing, capture, equalization, and game overlays stay
  outside this plan.
