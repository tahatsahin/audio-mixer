# Performance and stability audit

## Final audit measurements

A Release WPF probe used the production Quick Mixer window with simulated
controls and one read-only production Core Audio engine. The run did not
start the full desktop host, change live controls, enable the visual meter
timer, or change user configuration. Windows build 26300 reported 12 logical
processors, 15 render endpoints, three active endpoints, seven audio sessions,
and a 1920 × 1032 pixel work area.

Each run warmed the popup with 10 cycles. It then measured idle, two batches
of 50 open and dismiss operations, and a 10-second idle interval after
forced managed collection. Each cycle waited about 35 ms with the popup
shown and 25 ms after dismissal. CPU is process CPU time per wall-clock
interval as a percentage of one logical core. Memory and handle counts are
end samples. GDI and USER counts come from `GetGuiResources`. [Windows API documentation](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getguiresources)

| Test interval | Wall time (s), before / after | CPU %, before / after | Private MiB, before / after | Handles, before / after | GDI / USER, before → after | Managed allocated MiB, before / after |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Idle after warm-up | 10.01 / 10.01 | 15.766 / 14.045 | 79.86 / 84.85 | 692 / 679 | 19/26 → 20/29 | 0.05 / 0.05 |
| First 50 cycles | 6.06 / 4.59 | 87.356 / 68.744 | 97.66 / 90.70 | 798 / 683 | 19/29 → 20/32 | 95.91 / 61.22 |
| Idle between batches | 10.01 / 10.00 | 6.086 / 2.031 | 87.87 / 91.16 | 795 / 680 | 19/27 → 20/30 | 0.01 / <0.01 |
| Second 50 cycles | 5.91 / 4.34 | 57.342 / 33.097 | 104.57 / 92.40 | 896 / 683 | 19/29 → 20/32 | 96.45 / 61.45 |
| Idle after forced collection | 10.00 / 10.00 | 0.000 / 0.000 | 93.63 / 92.61 | 893 / 680 | 19/27 → 20/30 | 0.02 / 0.01 |

Before reuse, the two 50-cycle batches ended at 798 and 896 total process
handles. Every popup HWND was disposed, and zero of 110 popup window objects
survived forced collection. This establishes process handle growth under the
churn test. The individual handle types responsible for that growth were not
identified. After reuse, both batches ended at 683 handles. Dismissal hid the
same HWND and cleared its data context on every cycle. The final close
released the HWND. The reuse run had one additional GDI object at the
sampled endpoints. Working sets after the final idle interval were
169.96 MiB before reuse and 158.64 MiB after reuse.

The read-only native meter test processed 250 batches and returned 1,250
scoped readings in about 10 seconds per run. It used 1.560% of one logical
core before reuse and 0.468% afterward. This native sampling path is
shared by both runs. These figures describe a diagnostic load with simulated
popup controls. The 0.000% settled sample means no sampled CPU-counter
advance. Full desktop idle CPU and in-game impact remain unverified.

## Earlier adapter-only measurement methodology

The audit inspected the desktop, Application mixer and settings services,
and Windows adapter. A separate .NET Release console probe instantiated
the production Windows audio engine, enumerated live endpoints and sessions,
and warmed the meter API before collecting samples. The probe did not change
volume, mute, default devices, routing, or the user's configuration. It did
not capture or record audio.

The Windows machine reported build 26300, 12 logical processors, three active
playback endpoints and seven sessions, five on the multimedia default.
Each run measured about 10 seconds idle, then two consecutive 10-second
intervals with one awaited meter batch per 40 ms tick. CPU is process CPU time
divided by elapsed time, expressed as a percentage of one logical core.
Working set, committed private memory, and handle counts are end samples.
Allocation deltas are process-wide managed allocations. Batch p95 includes
queueing, native meter reads, and result delivery, plus probe overhead.

This is a live adapter benchmark, not a WPF renderer or a gaming benchmark.
It did not change what audio was playing. Short CPU intervals have timer,
scheduling and JIT noise. A reported 0.000% means the sampled CPU counter
did not advance in that interval.

## Earlier adapter-only results

| Adapter run | Window (s) | CPU (% of one core) | Working set / private (MiB) | Handles | GDI / USER | Managed bytes allocated | Batches / returned samples | Batch p95 (ms) |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Baseline idle | 10.01 | 0.000 | 36.36 / 9.79 | 328 | 0 / 3 | 6,824 | 0 / 0 | — |
| Baseline 25 Hz | 10.01 | 2.497 | 37.43 / 9.74 | 340 | 0 / 4 | 294,216 | 250 / 1,750 | 0.346 |
| Baseline 25 Hz repeat | 10.01 | 0.625 | 37.76 / 10.05 | 343 | 0 / 4 | 278,392 | 250 / 1,750 | 0.308 |
| Scoped idle | 10.00 | 0.000 | 36.98 / 10.61 | 328 | 0 / 3 | 7,456 | 0 / 0 | — |
| Scoped 25 Hz | 10.02 | 2.496 | 37.87 / 10.70 | 341 | 0 / 3 | 293,808 | 250 / 1,250 | 0.304 |
| Scoped 25 Hz repeat | 10.00 | 0.469 | 38.08 / 11.17 | 341 | 0 / 4 | 279,064 | 250 / 1,250 | 0.265 |

Scope filtering eliminated 500 off-endpoint readings in each 250-batch
interval. CPU and allocations did not consistently improve in these short
runs. The optimized probe then warmed the recovery path and completed 20
software rebinds. It retained three available endpoints and 348 total process
handles before and after the cycles, with zero GDI and five USER objects at
the end. These counts do not prove absence of individual COM or GDI leaks
under prolonged use.

Debug and Release each built with zero warnings and errors and passed all
123 tests. The builds used cached packages with NuGet auditing disabled for
the verification commands. Meter regression coverage includes scope
forwarding and a pending sample finishing after the view reopens on another
endpoint.

## Code and lifecycle review

| Area | Finding and verification |
| --- | --- |
| CPU and background work | Idle audio and view-model workers wait on channels. The desktop has one meter timer and one in-flight meter operation. Hidden, minimized and sessionless views stop sampling. The audit removed off-endpoint meter calls and deferred hidden card reconciliation. |
| Dispatcher and sliders | The desktop coalesces pending slider edits by control. Native calls are queued to the MTA worker. The dispatcher still groups and sorts rows when visible and updates meter bars only when a quantized percentage or activity state changes. Real interactive slider latency was not measured. |
| Memory and icon cache | Icon results are frozen WPF images, with a 128-entry cache and two extraction slots. Shell HICONs are destroyed after copying, PIDLs are freed, and Shell COM initialization is balanced. Identified application state can grow over a long run by design because it preserves mixer preferences. GDI endurance during real icon and window churn remains untested. |
| Native and COM lifetime | One MTA worker owns device/session COM calls. Device, enumerator, property-store, manager and session references have explicit release paths. Callback pointers queued across threads are retained and released. The worker now handles expected interop failures in queued notifications instead of letting them escape the loop. |
| Sessions and subscriptions | Session creation notifications and initial enumeration share a session-key registry. Expiration and disconnection remove controls and callbacks; snapshot reads also check expiration. The mixer tests verify new sessions inherit app and category settings and that departed sessions do not prevent writes to survivors. Live session expiration timing was not exercised in this audit. |
| Playback and resume | Playback roles and endpoint IDs drive monitored scope. Endpoint replacement closes master and session subscriptions before releasing COM references. Resume uses a bounded rebind on the worker. Software rebinds were measured separately from physical sleep, unplug and Bluetooth profile changes. |
| Mixer math and external Windows changes | Tests cover repeated ChatMix motion without base drift, zero gain, independent master metadata, application and category mute, revisioned external changes, and shutdown readback that preserves intervening user changes. The single-host lease and write origin prevent the tested feedback paths. Physical Windows-volume race and audible behavior were not exercised in this audit. |
| Persistence and overrides | A single debounce timer and serialized atomic replacement hold back slider-related writes. Identical mixer profiles are ignored. Mixer-only edits no longer fan out settings-view notifications. Override edits remain explicit, with their own locked atomic update and preservation of malformed files. Settings write frequency under continuous physical dragging was not measured. |
| Shutdown and error handling | Explicit exit stops UI timers and hotkey registration, saves settings, checks owned session writes before restoration, then frees the worker, tray and activation resources. Force-close and OS termination can interrupt cleanup. The native work queue is still unbounded under a sustained callback storm; measurements did not simulate such a storm. |

The source uses documented Core Audio controls and meter reads. It has no
capture, virtual-driver, or added audio processing pipeline, and normal
usage has no administrator elevation requirement. The idle target below
0.5%, low CPU while gaming, and responsiveness under load remain targets for
the full desktop application.

## Manual testing still required

1. Compare the Release desktop process at 25 Hz visible, 10 Hz visible, and
   minimized or closed to tray. Use the same sessions and playback for each
   60-second run. Repeat with a game running and record one-core-normalized
   CPU, private memory, total handles, GDI and USER counts.
2. Record a Windows Performance Recorder trace while moving sliders quickly
   and while creating or closing many sessions. Check dispatcher latency and
   the audio-worker queue. Monitor changes to `settings.json` during the same
   run to verify one coalesced save after the final movement.
3. Cycle USB and Bluetooth endpoints and separately exercise actual sleep and
   wake. Verify session creation, expiry, master callbacks, and cleanup of
   subscriptions while repeatedly reconnecting the monitored device.
4. Repeat icon and window open/close cycles and compare handle counts after
   warm-up. Test normal exit and Windows shutdown with both app and category
   mute set, and make an external Windows Mixer edit immediately before exit.
