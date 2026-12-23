# AudioMix roadmap

AudioMix aims to make Windows session mixing and Game/Chat balance quick,
reliable, and accessible without additional audio drivers. The goals below
describe product direction. [GitHub Issues](https://github.com/tahatsahin/audio-mixer/issues)
is the source of truth for individual features, bugs, development tasks,
and their status. See the [changelog](CHANGELOG.md) for shipped changes.

| Priority | Product goal | Desired outcome |
| --- | --- | --- |
| 1 | Installer maintenance | Repair or uninstall an existing installation from Setup while retaining user preferences. |
| 2 | In-app updates | Find stable releases and install an update with user confirmation. Offer optional update notifications. |
| Next | Reusable mixer setups | Save and apply named profiles from the Full Mixer and Quick Mixer. Consider opt-in switching and settings backup once manual profiles are established. |
| Ongoing | Reliable, accessible mixing | Improve session and device recovery, classification diagnostics, and keyboard and screen reader access. |
| Later | Broader device and game support | Evaluate additional local game providers and monitoring more than one playback endpoint. Windows continues to handle routing. |

[Next steps](docs/NEXT_STEPS.md) outlines the near-term feature sequence.
The [implementation history](docs/ROADMAP.md) records earlier audit context.
Open or follow an issue for scope, acceptance criteria, or progress on a
specific change.
