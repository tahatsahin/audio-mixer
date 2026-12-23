# Audio mixing

The mixer keeps application base volume and mute, category volume and mute,
and ChatMix balance as separate controls. For each session it applies
`base volume × category volume × ChatMix gain`. Application and category
mute combine with logical OR. Mute leaves the volume scalar intact.

| Stored Game balance | Game gain | Chat gain |
| --- | --- | --- |
| 0.0 | 0.0 | 1.0 |
| 0.5 | 1.0 | 1.0 |
| 1.0 | 1.0 | 0.0 |

Gain changes linearly between those points. Media, System, and Other always
have a ChatMix gain of 1.0. The desktop slider position shows Chat's share,
which is the complement of the stored Game balance. At 50/50,
both gains are 100%, so ChatMix leaves both sides unattenuated. The effective
session level shown on the application card also includes application base
volume and category volume. A card with differing session levels shows a range.

The Windows output device's master volume is independent of these values.
AudioMix reads it in device snapshots, and the desktop master fader can
change it for the monitored device. It is never multiplied into a session
level. Windows endpoint scalars use an audio-tapered curve.
[Microsoft endpoint volume documentation](https://learn.microsoft.com/en-us/windows/win32/api/endpointvolume/nf-endpointvolume-iaudioendpointvolume-getmastervolumelevelscalar)

An external Windows volume edit sets a new application base volume, including
when ChatMix or category gain is zero or the application or category is muted.
AudioMix applies the latest reported external scalar as an absolute value.
With zero gain the session output remains zero until the gain rises. A
Windows edit that produces no change notification cannot be inferred. The session
slider can settle below the selected value when the category or ChatMix still
applies attenuation. An external mute edit updates application mute, while a
category mute still applies. AudioMix identifies its own writes by event
context and never interprets them as user edits. One desktop or diagnostics
mix host can write at a time per Windows session. Read-only diagnostics can
run alongside the mixer. Session changes and mix
commands are serialized. A departed session can be skipped while existing
sessions continue to receive updates.

An application that restarts with the same identity inherits its remembered
base and mute, even on a different device, while AudioMix is running. Mix
settings are saved by the desktop and last for the current run in diagnostics.
The desktop's exit mode can remove mixing effects, restore original session
levels while preserving external edits, or leave output in place. The
diagnostics mixer removes category and balance effects when it exits normally.
Force-closing either host can leave effective levels in Windows.
[Settings and exit behavior](settings.md)

## Manual verification

On Windows, start a Game and Chat application and let both produce a playback
session. Run from the repository root.

```powershell
dotnet build AudioMix.slnx
dotnet test AudioMix.slnx --no-build
dotnet run --project src/AudioMix.Desktop --no-build
```

Tab to the balance slider and use the arrow keys to move it. At physical
positions 0%, 25%, 50%, 75%, and 100%, check that the Chat-colored segment
reaches from the left edge to the thumb and that mint fills the remainder on
the right. Press **Reset** and confirm 50/50
balance. The category faders display their base volumes. Use diagnostics below
to verify the resulting effective levels and endpoint gains.

For numeric diagnostics, close the desktop mixer first and run
`dotnet run --project src/AudioMix.Diagnostics --no-build -- mix`.
In the mix prompt, record the displayed base volume and mute of each application
before changing it. The row number is from the most recent output.

```text
list
balance 0
balance 0.25
balance 0.5
balance 0.75
balance 1
category Chat 0.5
balance 0.5
category-mute Chat on
category-mute Chat off
list
```

Verify Game and Chat gains against the table and ensure other categories are
unaffected by balance. With Chat category volume at 0.5, set the Chat session
to 60% in Windows Volume Mixer. Run `list` again and verify the Chat base is
0.6 and effective volume settles at 0.3. Repeated `list` commands should leave
both values steady. Toggle an application's mute with `app-mute <row> on` and
check that unmuting the category preserves application mute. Restore the
recorded application values with `app <row> <volume>` and
`app-mute <row> on|off`, then use `quit`.
