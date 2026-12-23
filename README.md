# Orb

Orb adds a compact floating control surface to Windows for quick actions, media, timers, notifications, and system status.

![Orb appearance settings](docs/images/orb-appearance.jpg)

> **Early preview:** Orb is still under development. This release is for Windows x64.

## Highlights

- Quick actions, media controls, timers, and system status in a compact island
- File shelf, clipboard history, and notification history with rules for each app
- Eight positions: corners, top, bottom, left, and right
- Volume for each app, meeting join buttons, and microphone and camera indicators
- Optional song lyrics (lrclib.net) and weather (open-meteo.com), both off by default
- Appearance, animation, and screen-effect settings
- English and Arabic interface support
- Optional start-with-Windows setup

## Install

1. Download the latest `Orb-Setup-<version>.exe` from Releases.
2. Run the installer and choose whether Orb should start with Windows.
3. Open Orb Settings from the Start menu to customize the island.

The installer is self-contained; a separate .NET runtime install is not required. Orb is currently Windows-only.

## Known limitations

Orb is actively changing. Some hardware-specific quick toggles, multi-monitor behavior, and the Windows brightness flyout have not been fully verified. Review the release notes before installing an update.

## Updates

Orb checks GitHub for a new version when it starts and every few hours. Choose how it updates in **Settings > Updates**:

- **Automatic** (default): it downloads the new version and installs it while you're away from the PC.
- **Ask me first**: Orb shows a message and waits for you.
- **Only when I check**: Orb never checks by itself.

You can read what changed before and after each update. Orb installs an update only if its signature and checksum are valid. The check sends no personal information.

## Build from source

Requirements: .NET 10 SDK and Inno Setup 6.

```powershell
dotnet build Orb.slnx -c Release
.\tools\build-installer.ps1
```

The installer is written to `artifacts/Orb-Setup-<version>.exe`.

## Publish a release

1. Add the new version and its changes to the top of `CHANGELOG.md`.
2. Run `.\tools\release.ps1`. It sets the version number, builds the installer and signs `update.json`. It needs the private signing key in `%USERPROFILE%\.app-signing`.
3. Create a GitHub release with the tag `v<version>` and attach the installer and `update.json` from `artifacts/release/v<version>`. Don't mark it as a pre-release, because the app only looks at the latest full release.
