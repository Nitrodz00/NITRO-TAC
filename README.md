<p align="center">
  <strong>NITRO TAC</strong><br>
  Proprietary GameLoop performance optimizer and hardware telemetry dashboard<br>
  by <strong>Nitrodz00</strong> — for Windows x64.
</p>

## Download

<p align="center">
  <a href="https://github.com/Nitrodz00/NITRO-TAC/releases/download/v4.0.3/NITRO_TAC_4.0.3_Setup.exe"><strong>Download NITRO TAC 4.0.3 for Windows x64 (Setup.exe)</strong></a>
  <br>
  <a href="https://github.com/Nitrodz00/NITRO-TAC/releases/latest">Latest release, incremental patches and release notes</a>
</p>

This repository hosts the **official public downloads and automatic updates** for NITRO TAC. The source code is private and proprietary.

## What's new in 4.0.3

- **Screenshot upload with reports:** attach or capture an image on the **Report & Support** page. When **Include screenshot in the public issue** is checked (checked by default once an image is attached), the app converts it to PNG and uploads it with the report.
- **Screenshot embedded in the GitHub issue:** the Cloudflare Worker relay validates the image (PNG, JPEG or GIF up to 8 MB), stores it in Workers KV, and embeds it inside the public issue so the developer sees the report as text and image together.
- **Full user control and clear privacy:** uncheck the option to keep the screenshot local-only without uploading; the page warns that issues and included screenshots are public, and success or warning text reflects whether upload was actually confirmed.
- **Everything from 4.0.2 remains:** direct Report & Support delivery, bilingual quick replies, diagnostics-free reports and Winter Mode fixes. Incremental updates are available from 4.0.0, 4.0.1 and 4.0.2.

## Install

1. Download `NITRO_TAC_4.0.3_Setup.exe`.
2. Right-click the installer and choose **Run as Administrator**.
3. If Windows SmartScreen warns (the installer is not commercially code-signed yet), choose **More info → Run anyway**.
4. Complete the wizard and launch **NITRO TAC** from the desktop shortcut.

Requires Windows 10/11 x64. The installer is self-contained and includes the .NET runtime.

## Auto updates

Installed versions automatically check this repository's GitHub Releases for newer versions and verify downloads against `SHA256SUMS.txt`. You can also use **CHECK FOR UPDATES** inside the app.

## Important notes

- The tool may still contain bugs. If you find any issue, report it directly from the in-app **Report & Support** page — thank you.
- The current version is free to download and use. The tool may become paid in the future.

## License

NITRO TAC is **proprietary software** owned by **Nitrodz00**. **All rights reserved.** Public downloads are provided so anyone can use the official tool, but the source code is **not open source**: no permission is granted to copy, modify, redistribute, sublicense or sell the software or its source code without prior written permission. See [`LICENSE`](LICENSE) for the full terms.
