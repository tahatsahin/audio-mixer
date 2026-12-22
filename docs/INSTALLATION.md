# Installing AudioMix

Download from [GitHub Releases](https://github.com/tahatsahin/audio-mixer/releases)
when the first public release is available. Verify the download using the
[release checksums](RELEASING.md#verify-downloads) before launching it.

## Install

On Windows 11 x64, run `AudioMix-Setup-1.0.0-win-x64.exe` and follow the
wizard. Setup installs for the current user under
`%LOCALAPPDATA%\Programs\AudioMix` and adds **AudioMix** to Start and Windows
**Installed apps**. The desktop shortcut and launch after setup are optional.
The installer includes the runtime and uses the existing **Start with
Windows** setting in AudioMix.

The development installer is unsigned. Windows SmartScreen or organizational
policy may warn or block it. Verify the SHA-256 sidecar against the trusted
release before using it.

## Portable ZIP

Extract the entire `AudioMix-Portable-1.0.0-win-x64.zip` to a user-writable
folder and launch `AudioMix.exe`. The ZIP includes the runtime. Settings and
logs still live under `%LOCALAPPDATA%\AudioMix`. To upgrade, exit through
the tray and extract the new ZIP to a fresh folder. If you enabled **Start
with Windows**, toggle it off and back on from the new copy to update the
startup path.

## Upgrade and uninstall

To upgrade, use **Exit AudioMix** from its tray icon, then run the newer
installer. Setup reuses the installed location and Start menu shortcut.
If AudioMix or the mixing diagnostics is still running, close it and retry.
Closing the main window to the tray leaves AudioMix running. Explicit exit
lets the application complete its configured audio restoration.

To uninstall, exit AudioMix and choose **Settings → Apps → Installed apps →
AudioMix → Uninstall**. Uninstall removes installed files and shortcuts.
It removes the current user's startup entry only when it points at this
installation. Settings, logs, mixer configuration, and classification
overrides remain under `%LOCALAPPDATA%\AudioMix`. After reinstalling, toggle
**Start with Windows** off and on if you want to restore the removed entry.
Startup entries for another AudioMix location remain in place.

## Windows verification

Use the [release acceptance checklist](RELEASE_CHECKLIST.md#manual-release-acceptance)
when qualifying a packaged candidate.

The local installer smoke run used a non-elevated Windows token. It installed 1.0.0, launched the installed
executable in WPF verification mode, and upgraded it to a local 1.0.1 test
build. A mixer mutex fixture blocked both upgrade and uninstall. The run
also verified startup-entry preservation and cleanup, uninstall and
reinstall, and unchanged user settings, overrides, and logs. The test
installation was removed.

1. On a clean Windows x64 standard-user account, install and check that
   Windows does not ask for administrator credentials. Check the Start
   shortcut, optional desktop shortcut, and version in **Installed apps**.
2. Launch from Start. Set a category level and classification override, then
   enable **Start with Windows** and exit normally.
3. Open AudioMix again and try the newer installer and the uninstaller. Check
   the running-app message and cancel once. Confirm AudioMix keeps running.
   Then exit through the tray and rerun the upgrade.
4. Verify one Start shortcut and one installed-app entry. Confirm the mixer
   settings, classification override, and startup entry survive.
5. Uninstall, verify the installed files and shortcuts are removed and the
   owned startup entry is gone, then reinstall and confirm the saved mixer
   settings return. Check live audio restoration with a disposable session.
