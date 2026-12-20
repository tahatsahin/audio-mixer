# Audio mixing

The mixer keeps application base volume and mute, category volume and mute,
and ChatMix balance as separate controls. For each session it applies
`base volume × category volume × ChatMix gain`. Application and category
mute combine with logical OR. Mute leaves the volume scalar intact.

| Balance | Game gain | Chat gain |
| --- | --- | --- |
| 0.0 | 0.0 | 1.0 |
| 0.5 | 1.0 | 1.0 |
| 1.0 | 1.0 | 0.0 |

Gain changes linearly between those points. Media, System, and Other always
have a ChatMix gain of 1.0.

An external Windows volume edit sets a new application base volume. The session
slider can settle below the selected value when the category or ChatMix still
applies attenuation. An external mute edit updates application mute, while a
category mute still applies. AudioMix identifies its own writes by event
context and never interprets them as user edits. Session changes and mix
commands are serialized. A departed session can be skipped while existing
sessions continue to receive updates.

Mix settings last for the current run. When the diagnostics mixer exits normally
it removes category and balance effects, restoring the current application base
volume and mute on live sessions. Explicit application changes and external
changes are reflected in those restored levels. Force-closing the host can
leave the last effective levels in Windows.

## Manual verification

On Windows, start a Game and Chat application and let both produce a playback
session. Run from the repository root.

```powershell
dotnet build AudioMix.slnx
dotnet test AudioMix.slnx --no-build
dotnet run --project src/AudioMix.Diagnostics --no-build -- mix
```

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
