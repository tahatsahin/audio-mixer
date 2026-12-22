# AudioMix implementation audit

## Final stability, usability and performance audit

This pass began at `bcba02d` and inspected the tray handlers, both mixer
windows, the shared slider, the Windows Core Audio adapter, and the settings
store. See [Testing](TESTING.md) for verification status and [Performance](PERFORMANCE.md)
for the measured results. The Phase 4 findings below are historical.

| Area | Finding and disposition |
| --- | --- |
| Shutdown and Windows edits | **High, reproduced and fixed.** Exit first applied revision ordering, then could replace the winning application base volume with an older session's readback. A regression test reproduced the older value being persisted. Known notifications now retain revision order. A physical readback that does not match a newly delivered edit still protects an intervening Windows change. Coverage includes reversed session enumeration and all three exit policies. |
| Endpoint recovery | **Medium, fixed by inspection.** An enumeration error could leave the registered device enumerator treated as ready. The next request now retries an unsuccessful inventory refresh. Console, multimedia and communications role changes all invalidate diagnostic metadata. The Windows default selection still follows the multimedia role. |
| ChatMix readouts | **Low, fixed by inspection.** Gain readouts were based on the last completed audio snapshot while the two balance percentages used the current slider value. Both readouts now derive from the same bound value and existing mixing policy. |
| Exit confirmation and settings | **Low, fixed by inspection.** Nested UI messages could enter exit confirmation again. The desktop now permits one confirmation at a time and rechecks shutdown state afterward. Window placement still uses debounced persistence. Moving and resizing the window now skip general settings notifications. |
| Slider interaction | WPF handles keyboard and ordinary thumb drags. Track presses capture the slider and use the native range, direction and tick behavior. The template retains expanded transparent hit targets. Wheel input accumulates sub-detent deltas and releases when the pointer leaves. Physical mixed-DPI coverage remains open. |
| Tray and Quick Mixer | **Medium, measured.** Repeated creation of new popup windows produced rising process handle counts and heavy allocation. AudioMix now uses one lazily created popup, hides it and detaches mixer bindings on dismissal, and releases its HWND at exit. One notification icon still selects the native menu or the popup. The inline overflow stays in the popup HWND. Explorer overflow, auto-hide, and the real-app shutdown path still require manual coverage. |
| Shared state and worker ownership | The desktop composition root creates one engine after acquiring the session lease. The popup binds to the same view model and holds no audio engine, session subscriptions, persistence service, or meter timer of its own. Audio monitoring continues when the Full Mixer is hidden. |
| COM, icons and native cleanup | One MTA worker owns endpoint and session registration and release. Session callbacks use a retained pointer around queued delivery. NAudio's meter wrapper shares the session interface and has no callback registered by AudioMix. Icon extraction uses bounded caches and two workers, freezes WPF images, and releases HICONs, PIDLs, and shortcut COM references. [NAudio 2.2.1 session wrapper](https://raw.githubusercontent.com/naudio/NAudio/v2.2.1/NAudio.Wasapi/CoreAudioApi/AudioSessionControl.cs) |
| Remaining verification | Core Audio service restarts, unplug/reconnect, sleep and resume, Windows Volume Mixer interaction with real playback, long gaming sessions, sustained callback storms, and icon-cache endurance remain manual. |

## Phase 4 baseline audit

The audit inspected the source and xUnit suite at the Phase 4 baseline
(`59f8db9`) and verified the audit changes separately. The desktop currently
mixes existing Windows playback sessions through the application and Windows
adapter layers. The audit added no UI controls, device routing, or driver work.

## Confirmed defects and observed gaps

| Finding | Status and severity | Cause and disposition |
| --- | --- | --- |
| Chrome appeared in Other | **Broken default, medium. Fixed.** | The embedded rules had no `chrome.exe` entry. Added a Media default with regression coverage for casing and override precedence. |
| Bad override data disabled the mixer | **Broken, high. Fixed.** | Each mix operation, including restoration on exit, awaited strict classification before reaching session writes. Invalid JSON or an unreadable overrides file could disable controls and leave session attenuation applied. The mixer now reports the problem and uses the last valid classifier or the built-in rules if none were loaded. It retries the read on subsequent operations. The diagnostics classification and preference-edit paths continue to report malformed input rather than overwriting it. |
| Discord and Chrome sometimes show generic icons | **Partially implemented, medium.** | The row uses the first grouped session's PID and tries each current PID only when it changes. Lookup can return no image if the process exits, access fails, the module does not match, or the Shell lookup fails. It has no same-PID retry, does not scan sibling sessions, and does not report the failed step. The exact cause of the originally observed fallbacks is unverified. In this audit both programs' modules were accessible and the existing icon provider returned images for the sampled sessions. |
| Raw process names | **Partially implemented, low.** | `ApplicationStrip.Name` strips the executable extension. It never uses a file description, Shell display name, or session display name. Metadata read during this audit reported **Google Chrome** and **Discord**, so friendly names are available in these examples. |
| ChatMix percentages | **Implemented in diagnostics, not exposed in WPF, low.** | The slider binds the balance position and has a directional tooltip. WPF shows no numeric position or per-side gain; the console prints a numeric balance. Per-side gains exist in the mixing calculation, with center meaning full gain on both sides. |
| Effective attenuation | **Implemented, not exposed in WPF, medium.** | The mixer returns `MixedSession.Effective` and diagnostics prints it. WPF displays application base and category controls. It does not show resulting volume, applied gain, or effective mute when only the category is muted. |
| Audio activity meters | **Missing, medium.** | The adapter reads the active/inactive session state and the session volume scalar. The application port, adapter and UI have no peak-level sampling path. These state and scalar values cannot serve as signal meters. |
| Master volume control | **Missing, medium.** | Session `SetMasterVolume` belongs to `ISimpleAudioVolume` and affects an individual session. The source has no endpoint-volume adapter, application-wide master gain, or WPF master control. |
| Output device selection | **Missing, medium.** | The desktop shows the multimedia default and active device names on hover. The audio adapter enumerates all active render endpoints. There is no selected-device state or setter for changing the Windows default, selecting a mixer scope, or rerouting streams. |

### Chrome root-cause checks

- **Executable normalization.** Built-in and override matching use ordinal case-insensitive dictionaries; rule keys are exact executable filenames. Diagnostics reported `chrome.exe` from the actual session. Before the fix, `classify CHROME.EXE` returned Other and `classify DISCORD.exe` returned Chat.
- **Embedded resource.** The application project embeds `ClassificationRules.json` and loads the named manifest stream. Discord matched the same resource. The Chrome entry was absent from the source JSON, so the classifier took its ordinary unknown-app fallback.
- **Persisted override.** The preferences file was absent for the Windows user sampled in this audit. No user preferences were created, changed, or removed. On another installation an existing Chrome override still wins, including an explicit Other override.
- **Application identity.** Chrome had a resolved executable and its mix key derives from that filename. The filename-based mix grouping and rule lookup serve different purposes; neither dropped Chrome's executable.
- **After the fix.** The rebuilt diagnostics classified `CHROME.EXE` as Media and also reported Media for the live `chrome.exe` session. The unit suite checks the embedded default and an explicit Other override in temporary preferences.

## Technical review

Status summarizes implementation; the verification column distinguishes source
review and automated checks from Windows behavior observed during this audit.

| Area | Status | Evidence, risk, and proposed next check |
| --- | --- | --- |
| 1. Audio session discovery | **Fully implemented for active render endpoints.** | The Windows adapter enumerates active output devices, obtains the multimedia default, and enumerates each session manager. Live diagnostics in this audit returned three playback endpoints and seven sessions. This was discovery/readback only. No capture service exists. |
| 2. Session creation and expiration | **Implemented; lifecycle not yet verified in this audit.** | Registers before enumerator count, adopts sessions from callbacks, and removes expired/disconnected sessions. Snapshot refresh also removes sessions reported expired. Inactive is a distinct state and can remain visible. Exercise new playback, inactivity, expiration, and recreation with diagnostics `watch`. |
| 3. Application identity resolution | **Partially implemented.** | One PID and executable basename are resolved at registration. Failed lookups are not refreshed for that session. There is no full path, package identity, or friendly-name metadata in the model. The adapter does not distinguish the successful multi-process return from a single-process result. Same-named binaries can share a row, category, mute and volume. Check packaged, multi-process, protected, and short-lived apps. [Core Audio GetProcessId behavior](https://learn.microsoft.com/en-us/windows/win32/api/audiopolicy/nf-audiopolicy-iaudiosessioncontrol2-getprocessid) |
| 4. Classification loading and normalization | **Fully implemented for exact filenames.** | Embedded JSON is loaded once. Both JSON rule maps are case-insensitive and valid rule names require a basename ending in `.exe`. Missing or unknown executable metadata maps to Other unless Windows identifies system sounds. Chrome default corrected and verified above. No matching by full path, fuzzy name, or browser tab. |
| 5. User-defined classification overrides | **Fully implemented for known executables; UI removal missing.** | Desktop reassignment saves an override; diagnostics can set or remove one. Tests prove round trip, case-insensitive precedence, invalid-file preservation, and removal. Audit did not interactively change or persist a desktop reassignment. |
| 6. Multiple sessions per application | **Fully implemented for filename grouping.** | Session writes use endpoint plus session instance ID. The mixer fans out a shared base and mute and WPF groups rows by the mix ID. Tests cover different endpoints, new sessions, and reconnect with the same executable. Live readback found two Discord sessions. Shared-write behavior was not exercised on Windows in this audit. |
| 7. Base and effective volumes | **Fully implemented; effective state hidden in WPF.** | The coordinator stores a base independently and recomputes from it; tests check repeated refresh and restoration. For a newly seen application the first session seeds base volume. Another session's original level can be overwritten when grouping. Verify whether grouped initialization should be configurable before adding persistence. |
| 8. ChatMix calculations | **Fully implemented; numeric UI partial.** | Linear piecewise gain gives full Game and Chat at center and attenuates only the opposite side toward each endpoint. Tests cover endpoints, center, intermediate gains, and unaffected categories. Physical playback changes were not tested. |
| 9. Mute behavior | **Fully implemented at application/category level.** | Effective mute is logical OR; controls remain independent and muting does not zero the scalar. Any muted session in the initial group seeds application mute, so distinct pre-existing session mute states are merged. Automated tests cover the truth table and category unmute preserving app mute; no Windows mute write was performed. |
| 10. External Windows volume changes | **Implemented; concurrency and hardware behavior not yet verified in this audit.** | Writes use an instance-specific event context. Callbacks diff the scalar and mute against the prior notification, and the mixer folds only newer per-field revisions into base and mute. Tests cover repeated edits, latest revision, zero gain, and fake event-loop processing. Two active mixer hosts have different contexts and can interpret each other's attenuated writes as external edits. This is a high-risk source finding; reproduce using isolated sessions and enforce a single active writer or shared origin before relying on multi-host operation. |
| 11. Device changes | **Partially verified.** | Endpoint callbacks refresh the topology and close removed endpoints; the default is read for the multimedia role. Initial listing worked. Default switching, unplug/reconnect, Windows Audio service restart, and recovery from transient enumeration or activation failures were not exercised. A failed initial manager open has no explicit retry until another topology notification, and session disconnection removes the session without necessarily rebuilding the manager. |
| 12. COM resource management | **Implemented; endurance not verified.** | One MTA thread owns audio COM work. Endpoint, manager, enumerator, session, and property-store references have explicit release paths, with `PropVariantClear` for names and `AddRef`/release around queued session pointers. Source review found no directly demonstrated audio RCW leak. Measure handle/RCW counts under churn and shutdown. Shell icons use `DestroyIcon`; `GetAsync` does not explicitly initialize COM on its lookup worker even though the Shell API requires it. The icon probe succeeded with and without explicit initialization on this machine, so that omission is a portability risk, not a confirmed cause of the reported fallback. [SHGetFileInfoW requirements](https://learn.microsoft.com/en-us/windows/win32/api/shellapi/nf-shellapi-shgetfileinfow) |
| 13. Event subscription lifecycle | **Implemented; churn not verified.** | Registration is paired with unregister on teardown, startup failure, and endpoint/session removal. Queued actions check object identity before updating expired instances. Verify callbacks during stop, device changes, and burst churn; the native callback queue is unbounded and unexpected callback-action exceptions can escape the worker loop. |
| 14. Thread safety | **Partially verified.** | Actor-like MTA worker owns native state, `SemaphoreSlim` serializes mix operations, WPF updates are applied on its dispatcher, and the UI coalesces pending edits. The channel assumes one consuming monitor per engine. Fake tests verify serialized behavior and cancellation; real callback ordering, abrupt exit, and concurrent mixer hosts were not tested. |
| 15. Configuration persistence | **Partially implemented.** | Only classification overrides persist. The JSON adapter locks read/modify/write across writers, replaces through a temporary file in the same directory, and preserves invalid input. Base/category levels and mutes, balance, and a device preference are not persisted. The audit fix keeps mixing/restore available if preference reads fail. |
| 16. Background CPU and memory | **Not yet verified by measurement.** | There is no periodic meter or discovery polling. The MTA worker and change readers wait when idle. Each invalidation or slider reconciliation rebuilds snapshots and rereads override JSON; the callback work queue, identified-app mix state, and successful icon cache have no fixed cap. Profile idle, drag bursts, device churn and long sessions before adding meters. |
| 17. Existing test coverage | **Strong in Core/Application; partial end to end.** | The checked-in suite covers input ranges, rule loading and persistence, grouping and disconnection with fake endpoints, mix curves, mute, external revisions, repeated refresh, and snapshot metadata. New tests cover Chrome and fallback/restore after invalid JSON. No checked-in test drives native COM callbacks, WPF bindings, physical devices, or resource endurance. |

## Verification completed

- Built the solution with zero warnings and zero errors and ran all 64 xUnit
  cases successfully. Used an isolated build output so an open desktop preview
  could not lock the target executable.
- Ran read-only Windows diagnostics before and after the Chrome rule change.
  Verified live endpoint/session enumeration, current Chrome and Discord
  process identities, and Chrome's classification change.
- Queried executable module metadata and invoked the existing WPF icon provider
  for sampled live Chrome and Discord session PIDs. Both returned an image.
  Repeated with explicit COM initialization and obtained the same result.
- No live volume or mute writes, audible attenuation, endpoint/default switching,
  session churn, desktop interaction, mixed-DPI transitions, or CPU/handle
  benchmarks were exercised during this audit.

## Manual follow-up commands

```powershell
dotnet build AudioMix.slnx
dotnet test AudioMix.slnx --no-build
dotnet run --project src/AudioMix.Diagnostics --no-build -- classify CHROME.EXE
dotnet run --project src/AudioMix.Diagnostics --no-build -- list
dotnet run --project src/AudioMix.Diagnostics --no-build -- watch
```

For physical checks, use [Windows audio verification](windows-audio-verification.md)
and [desktop verification](desktop.md). Leave any existing Chrome override in
place. Verify the default with the automated test or a separate preferences file.
