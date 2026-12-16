# Orb

Orb adds a compact floating control surface to Windows for quick actions, media, timers, notifications, and system status.

![Orb appearance settings](docs/images/orb-appearance.jpg)

> **Early preview:** Orb is still under development. This release is for Windows x64. The app has no automatic app updater yet; check the [latest release](../../releases/latest) for updates.

## Highlights

- Quick actions, media controls, timers, and system status in a compact island
- File shelf, clipboard history, and notification panels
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

## Build from source

Requirements: .NET 10 SDK and Inno Setup 6.

```powershell
dotnet build Orb.slnx -c Release
.\tools\build-installer.ps1
```

The installer is written to `artifacts/Orb-Setup-<version>.exe`.
