# AudioMix changelog

## 1.1.0

- Detect installed Steam games from local library manifests and the audio
  session's executable path, even when the game has no built-in rule.
- Show Steam's game title on verified Full Mixer cards. Existing category
  overrides, volumes, and mute settings continue to apply.
- Add classification diagnostics for the display name, executable path,
  category, reason, and Steam AppID when matched.
- Make hover tooltips readable in the dark theme in both mixers.
- Show **AudioMix** as the application name in Windows taskbar settings.

## 1.0.1

- Corrected the ChatMix track in Full Mixer and Quick Mixer. The Chat color
  runs from the left edge to the thumb, and the Game color continues to the
  right edge. Moving right favors Chat, and moving left favors Game.
- Simplified ChatMix with category icons and a centered Reset button.
  Category faders continue to show their configured base volumes.
- Removed the Full Mixer's Compact Mode setting. Existing settings files
  remain compatible, and the tray Quick Mixer is still available.

## 1.0.0

First public release under the MIT License.

- Windows playback session discovery, friendly application names and icons,
  built-in categories, and persistent classification overrides.
- Individual application and category volume and mute, with independent
  Game/Chat balance and endpoint master controls.
- Full Mixer, tray Quick Mixer, native activity indicators, and configurable
  monitoring of one playback endpoint.
- Persistent mixer settings and explicit exit behavior, including preservation
  of the most recent external Windows session edit during shutdown.
- Windows 11 x64 self-contained installer and portable ZIP with SHA-256
  checksums. The installer supports per-user installation and upgrades.
- Configurable global shortcuts for common mixer controls.
