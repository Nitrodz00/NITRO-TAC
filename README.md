<p align="center">
  <strong>NITRO TAC</strong><br>
  Proprietary GameLoop performance optimizer and hardware telemetry dashboard<br>
  by <strong>Nitrodz00</strong> — for Windows x64.
</p>

## Download

<p align="center">
  <a href="https://github.com/Nitrodz00/NITRO-TAC/releases/download/v4.0.5/NITRO_TAC_4.0.5_Setup.exe"><strong>Download NITRO TAC 4.0.5 for Windows x64 (Setup.exe)</strong></a>
  <br>
  <a href="https://github.com/Nitrodz00/NITRO-TAC/releases/latest">Latest release, incremental patches and release notes</a>
</p>

This repository hosts the **official public downloads and automatic updates** for NITRO TAC. The source code is private and proprietary.

## What's new in 4.0.5

- **PUBG in-game settings without ADB:** when GameLoop is fully closed, PUBG save files (`Active.sav` and `SettingConfig_Slot.sav`) are patched offline inside `Image\data.vhd`, with backup and restore, so applying settings works even when GameLoop 7 / Android 13 blocks unrooted ADB access to app-private saves.
- **Official GameLoop keymaps:** bundled official 2K, 1080P and 720P layouts are selected automatically for 16:9 profiles by screen height, and imports, applies and restores now target the live keymap mode (`44484`) instead of the legacy mode 5.
- **Device allocation protection:** validation now uses physical CPU cores and currently available RAM, warning when the VM uses all physical cores or leaves too little free memory.
- **More robust Session Guard:** per-item restore state, pointer-precision-only mouse restore, already-off settings are not journaled, a retry limit, stale journals can be closed without restoring, and the startup restore prompt honors its setting.
- **Honest ADB pre-check and standby purge default:** a clear diagnosis replaces the raw `Permission denied` error and explains when GameLoop must be closed; standby memory purge before launch is now off by default.
- **Everything from 4.0.4 remains:** the redesigned mandatory update window, the Clean Reinstall page and all earlier features. Incremental updates are available from 4.0.1, 4.0.2, 4.0.3 and 4.0.4.

## Install

1. Download `NITRO_TAC_4.0.5_Setup.exe`.
2. Right-click the installer and choose **Run as Administrator**.
3. If Windows SmartScreen warns (the installer is not commercially code-signed yet), choose **More info → Run anyway**.
4. Complete the wizard and launch **NITRO TAC** from the desktop shortcut.

Requires Windows 10/11 x64. The installer is self-contained and includes the .NET runtime.

## Auto updates

Installed versions automatically check this repository's GitHub Releases for newer versions and verify downloads against `SHA256SUMS.txt`. You can also use **CHECK FOR UPDATES** inside the app.

## Important notes

- The tool may still contain bugs. If you find any issue, report it directly from the in-app **Report & Support** page — thank you.
- The current version is free to download and use. The tool may become paid in the future.
- **Clean Reinstall is destructive:** selected GameLoop traces are permanently deleted after typed confirmation. Review the inventory carefully before confirming; deleted data cannot be recovered.

## License

NITRO TAC is **proprietary software** owned by **Nitrodz00**. **All rights reserved.** Public downloads are provided so anyone can use the official tool, but the source code is **not open source**: no permission is granted to copy, modify, redistribute, sublicense or sell the software or its source code without prior written permission. See [`LICENSE`](LICENSE) for the full terms.
