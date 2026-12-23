# Nothing on Windows v0.1.5

## Audio visualizer and floating navigation

- Added an optional 64-bar audio spectrum that responds to real Windows playback. Enable it using the small spectrum button directly beneath the navigation bar. The visualizer follows the default playback device.
- The adjacent color button cycles through six gradients (Nothing, Aurora, Ember, Violet, Ice, and Rainbow). The selected gradient and enabled state are saved. The visualizer defaults to off.
- Navigation and visualizer now float over the scrolling page on translucent glass surfaces. The status message is hidden while the visualizer is active and returns when it is disabled. Toggling the bars keeps the navigation and both buttons stationary.
- Audio capture pauses while the window is minimized or hidden and resumes when restored if enabled. Playback samples are processed locally in memory and discarded.

## Install

In your existing app, use **Settings → Updates → Check for updates**, then **Download and restart**. Alternatively, extract the entire **NothingOnWindows-v0.1.5-win-x64.zip** and open `NothingOnWindows/NothingOnWindows.exe` after exiting the previous copy.

Includes .NET 10.0.13. Requires Windows 10 build 19041 or newer, x64, and Bluetooth. Corresponding source and SHA-256 checksums are attached.

## Validation

390 core checks and 388 UI/window/tray checks pass. Visualizer checks use synthetic spectrum levels for deterministic rendering and cover gradient and preference persistence, capture lifecycle, floating overlays, stationary controls, and scroll access at minimum and normal window sizes. Native Windows audio capture was also verified separately. No headphone settings were changed during these checks.

The app remains unsigned. Headphone (a), firmware 1.0.1.51, is hardware-tested; the other ten device profiles are experimental. Code is AGPL-3.0-or-later. Nothing names and product photographs remain separate from the code license. Runtime licenses and third-party notices are bundled. This project is unofficial and not endorsed by Nothing.
