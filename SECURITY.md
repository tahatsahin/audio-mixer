# Security and privacy

## Reporting a vulnerability

Open the repository's [Security tab](https://github.com/tahatsahin/audio-mixer/security) and choose **Report a vulnerability** if it is available. If it is unavailable, ask the maintainer for a private reporting channel before sharing technical details. Keep vulnerability details, proof-of-concept files, and affected user data out of public issues.

Include the AudioMix version, Windows version, reproduction steps, and impact. Share only relevant, redacted diagnostic information.

## Local data and network behavior

AudioMix uses Windows Core Audio and local Windows shell and process information to identify and control playback sessions. The desktop application has no telemetry client, automatic updater, or diagnostic-upload feature in the current implementation. Downloading packages, building with NuGet, and Windows services such as SmartScreen have their own network behavior.

Steam game detection reads local Steam installation paths and library manifests. It makes no Steam account or web requests. Classification diagnostics can show a matched Steam title and AppID along with the executable path.

AudioMix stores mixer settings, classification overrides, and rolling logs under `%LOCALAPPDATA%\AudioMix`. If enabled in Settings, **Start with Windows** creates a startup entry for the current user. The diagnostics copy command puts information on your clipboard for you to review and share.

Logs and diagnostics can include app or process names, executable paths, endpoint information, timestamps, or other machine details. Redact usernames, personal paths, device identifiers, tokens, and any unrelated data before sharing. Send excerpts that show the relevant issue.
