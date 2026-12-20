# Audio activity meters

AudioMix reads a single normalized peak from each session that exposes NAudio's
Core Audio meter. Application and category activity are the maximum of the
available session peaks in that group. The result indicates activity across
sessions, including across devices. It does not measure a separately mixed bus,
loudness, or stereo channel levels.

Microsoft documents where endpoint peaks are measured relative to endpoint
volume. This does not establish where a particular session meter falls relative
to every session effect, mute, or fader. AudioMix displays the reported session
peak without applying its own volume or mute adjustments to the reading.
[Microsoft Core Audio metering](https://learn.microsoft.com/en-us/windows/win32/api/endpointvolume/nn-endpointvolume-iaudiometerinformation)

A peak rises immediately and decays over elapsed time. The bar's activity
label changes to Silent once the displayed peak drops below the threshold.
Unavailable means there was no valid reading for the row. Unsupported,
expired, and disconnected sessions do not contribute a peak. Hardware or
exclusive-mode paths can differ in which signals are exposed.

## Rate and manual checks

```powershell
dotnet build AudioMix.slnx
dotnet test AudioMix.slnx --no-build
dotnet run --project src/AudioMix.Desktop --no-build -- --meter-hz 25
```

The default is 25 Hz. Specify an integer from 5 through 30 to select another
rate for the current launch. This is a target rate. Busy UI or a slow native
batch can lower the observed rate. Sampling stops while the window is hidden
or minimized and when there are no sessions. One batch already in progress
may finish after hiding, but its result is discarded.

1. Play and pause audio in a supported application. Check the application and
   category bars rise, decay, and settle at Silent. Play two applications in
   the same category and confirm the category follows the higher reading.
2. Change app volume, category volume and mute while playback continues.
   Record what the session meter actually reports on that device. Treat the
   result as activity even if the audible output drops to zero.
3. Close the playback app or disconnect a removable output. Check that the
   old session stops contributing and other sessions continue updating.
4. Minimize and restore AudioMix. The next batch restarts the bars from fresh
   samples. Repeat at a lower rate, such as `--meter-hz 10`.

## Performance measurement

Use the same playback and number of sessions for each run. After warming up
for several seconds, sample CPU, working set, private bytes, and handles for
30 seconds with the desktop visible at 25 Hz, minimized, and visible at 10 Hz.
Repeat with many sessions and during a device disconnect. The following
PowerShell captures one interval. Substitute the current desktop PID if more
than one process matches.

```powershell
$desktop = Get-Process -Name AudioMix.Desktop | Select-Object -First 1
$before = Get-Process -Id $desktop.Id
$watch = [Diagnostics.Stopwatch]::StartNew()
Start-Sleep -Seconds 30
$after = Get-Process -Id $desktop.Id
[pscustomobject]@{
    CpuPercentOfOneCore = 100 * ($after.CPU - $before.CPU) / $watch.Elapsed.TotalSeconds
    WorkingSetMiB = $after.WorkingSet64 / 1MB
    PrivateMiB = $after.PrivateMemorySize64 / 1MB
    Handles = $after.HandleCount
}
```

The refresh scheduler is shared, with at most one asynchronous batch in
flight. Progress bindings publish only when the rounded percentage or
activity state changes. The test suite verifies aggregation, decay,
unavailable readings, topology removal, and hidden in-flight handling.

A Windows playback probe obtained meter samples from seven existing sessions
and measured a nonzero peak of 0.0140 from a brief test tone. The 72 sampled
batches averaged 0.794 ms round-trip on that machine. This measures the native
batch call and its queue, rather than desktop CPU usage or visible refresh rate.
Physical disconnection and visible-versus-minimized resource measurements
remain manual checks.
