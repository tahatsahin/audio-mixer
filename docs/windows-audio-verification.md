# Verify the Windows audio engine

Use an interactive Windows session with the .NET 10 SDK and a working playback
device. Run these commands from the repository root.

```powershell
dotnet build AudioMix.slnx
dotnet test AudioMix.slnx --no-build
dotnet run --project src/AudioMix.Diagnostics --no-build -- list
```

Compare the endpoint list and its `[default multimedia]`, `[default communications]`,
and `[unavailable]` markers with Windows Sound settings. Available devices can
also report master volume and mute. Start audio in two applications and run `list` again. Confirm
that each session includes its endpoint, instance ID, PID, executable when
available, activity, volume, and mute state. Compare the PID with Task
Manager's Details tab and volume and mute with Windows Volume Mixer.

## Set volume and mute

```powershell
dotnet run --project src/AudioMix.Diagnostics --no-build -- control
```

With a test application playing audio, enter the following commands at the
console prompt. Substitute the test application's displayed row for `1`. Record
the original values before changing them and restore those values before
entering `quit`.

```text
list
volume 1 0.35
mute 1 on
mute 1 off
list
quit
```

After each write the console prints a fresh list. If the rows change, look up
the test application's row again. Confirm the session's volume changes
without changing mute, and muting preserves the volume. Confirm the change in
Windows Volume Mixer or by listening at a comfortable level. With an
application that opens multiple Core Audio sessions, verify that each instance
has a separate row and only the selected instance changes in the console.

## Watch session and endpoint lifecycle

```powershell
dotnet run --project src/AudioMix.Diagnostics --no-build -- watch
```

1. Start playback in an application that has no existing session. Check for
   `Session added`. Stop playback and look for the inactive state. Close the
   application and wait for Core Audio to expire or disconnect its session,
   then check for `Session removed`. Windows controls expiry timing.
2. Open Sound settings with `Start-Process 'ms-settings:sound'`. Switch the
   default output while the watcher is running and confirm the default marker
   moves to the new multimedia endpoint.
3. Play audio on a removable device and unplug or disable it. Confirm the
   endpoint and its sessions disappear. Reconnect or enable the device and
   begin playback again. Confirm the endpoint and sessions reappear.
4. Press Ctrl+C to stop the watcher. Start it again and repeat playback to
   check callback registration and cleanup across runs.

The xUnit suite checks volume input validation. Live default switching,
physical endpoint removal and reconnect, and session expiry timing require
an interactive Windows audio setup. Brief changes may be coalesced into a
single snapshot. `watch` shows session additions and removals between snapshots.
