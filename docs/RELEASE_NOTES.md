# Nothing on Windows v0.1.6

## Visualizer and screenshots

- Removed the glass panel behind the audio visualizer. The spectrum bars and their toggle and gradient buttons float directly over the scrolling page. The floating navigation bar stays in place when the visualizer is toggled.
- Refreshed all six 440 × 800 README screenshots. The disconnected previews show the floating navigation and use sample spectrum levels to demonstrate the six gradients. [View the v0.1.6 screenshot gallery](https://github.com/DotsIsDev/NothingOnWindows/blob/v0.1.6/README.md#see-the-app).

<img src="https://raw.githubusercontent.com/DotsIsDev/NothingOnWindows/v0.1.6/docs/images/sound.png" width="280" alt="Sound page with spectrum bars and controls directly beneath the floating navigation bar">

## Install

In your existing app, use **Settings → Updates → Check for updates**, then **Download and restart**. Alternatively, extract the entire **NothingOnWindows-v0.1.6-win-x64.zip** and open `NothingOnWindows/NothingOnWindows.exe` after exiting the previous copy.

Includes .NET 10.0.13. Requires Windows 10 build 19041 or newer, x64, and Bluetooth. The release includes the corresponding source archive and SHA-256 checksums.

## Validation

390 core checks and 388 UI/window/tray checks pass. Visualizer checks cover spectrum rendering, gradient and preference persistence, capture lifecycle, and overlay layout and scrolling at minimum and normal window sizes.

The app remains unsigned. Headphone (a), firmware 1.0.1.51, is hardware-tested; the other ten device profiles are experimental. Code is AGPL-3.0-or-later. Nothing names and product photographs remain separate from the code license. Runtime licenses and third-party notices are bundled. This project is unofficial and not endorsed by Nothing.
