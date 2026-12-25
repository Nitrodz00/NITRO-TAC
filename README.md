<p align="center">
  <img src="docs/assets/app-icon.png" width="104" alt="NITRO TAC app icon">
</p>

<h1 align="center">NITRO TAC 3.3.43</h1>

<p align="center">
  <strong>Open-source, clean-room, free &amp; subscription-free GameLoop performance optimizer<br>
  and hardware telemetry dashboard.</strong><br>
  Built with <strong>C# / .NET 8 WPF</strong> for Windows x64.
</p>

<p align="center">
  <img alt="Platform: Windows x64" src="https://img.shields.io/badge/platform-Windows%20x64-0078D6?style=flat-square">
  <img alt=".NET 8" src="https://img.shields.io/badge/.NET-8.0-512BD4?style=flat-square">
  <img alt="UI: WPF" src="https://img.shields.io/badge/UI-WPF-00A86B?style=flat-square">
  <a href="https://github.com/Nitrodz00/NITRO-TAC/releases/tag/v3.3.43"><img alt="Version 3.3.43" src="https://img.shields.io/badge/version-3.3.43-00FF38?style=flat-square"></a>
  <img alt="Tests: 112 passed, 0 failed" src="https://img.shields.io/badge/tests-112%20passed%20%C2%B7%200%20failed-1F883D?style=flat-square">
  <img alt="Free and subscription-free" src="https://img.shields.io/badge/pricing-subscription--free-FFC400?style=flat-square">
  <img alt="No ads and no telemetry" src="https://img.shields.io/badge/ads%20%26%20telemetry-none-143E35?style=flat-square">
</p>

<p align="center">
  <a href="https://github.com/Nitrodz00/NITRO-TAC/releases/download/v3.3.43/NITRO_TAC_3.3.43_Setup.exe"><strong>Download NITRO TAC 3.3.43 for Windows x64 (Setup.exe)</strong></a>
  <br>
  <a href="https://github.com/Nitrodz00/NITRO-TAC/releases/latest">Latest release and incremental patches</a>
</p>

<p align="center">
  <img src="docs/assets/hero-banner.png" alt="NITRO TAC hero banner with neon-emerald tech grid, wave and rings" width="100%">
</p>

> **One clean desktop console for GameLoop optimization, diagnostics and verification.** Stage emulator display, graphics and window changes; align the 59-button GL FINAL keymap; manage device profiles; inspect frame stability and system readiness; and keep session tweaks reversible — all through a single, verified **Apply optimization** pipeline.

## Table of Contents

- [Overview](#overview)
- [Application Gallery](#application-gallery)
- [Features (9 Screens)](#features-9-screens)
  - [1. Home (Dashboard)](#1-home-dashboard)
  - [2. Display & Graphics](#2-display--graphics)
  - [3. Device Profile](#3-device-profile)
  - [4. Mouse & Keys Alignment](#4-mouse--keys-alignment)
  - [5. Boost Lab & Session Guard](#5-boost-lab--session-guard)
  - [6. Network](#6-network)
  - [7. Storage & Fast Import](#7-storage--fast-import)
  - [8. PC Check & Readiness](#8-pc-check--readiness)
  - [9. Settings & About (Guide)](#9-settings--about-guide)
  - [Close GameLoop](#close-gameloop)
- [Unified Apply & Safety Flow](#unified-apply--safety-flow)
- [Configs.db Reference](#configsdb-reference)
- [Safety & Clean-Room Principles](#safety--clean-room-principles)
- [Architecture (Honest)](#architecture-honest)
- [Tests](#tests)
- [Build & Run](#build--run)
- [Command-Line Options](#command-line-options)
- [Repository Layout](#repository-layout)
- [Screenshot Capture Status](#screenshot-capture-status)

---

## Overview

**NITRO TAC 3.3.43** is an open-source, clean-room, **free & subscription-free** GameLoop performance optimizer and hardware telemetry dashboard built with **C# / .NET 8 WPF**. It gives PUBG Mobile players on GameLoop one place to stage, review and verify emulator-side tuning without DLL injection, process hooking or kernel drivers. The only automatic network call is the startup GitHub Releases update check described below; network probes run only when you click them.

The application is organized around **9 screens** and a single bottom-bar **Apply optimization** pipeline. It keeps **GameLoop emulator settings** and **PUBG in-game targets** strictly separate, verifies configuration writes with read-back checks, and states clearly what each layer can and cannot prove.

**At a glance**

- **9 screens:** Home; Display & Graphics (Game, Engine, Window and Overlay tabs); Device Profile; Mouse & Keys Alignment; Boost Lab & Session Guard; Network; Storage & Fast Import; PC Check & Readiness; Settings & About (Guide).
- **Unified Apply:** final review dialog → full GameLoop shutdown → verified writes → restart (GameLoop, or PUBG if it was running).
- **Strict layer separation:** GameLoop emulator resolution, clarity gear, FPS cap, API and PUBG profile are handled separately from PUBG's own in-game graphics and frame-rate targets.
- **Input & layout:** Windows pointer controls plus a 59-button GL FINAL keymap adapted per Window profile and aspect.
- **Local-first and honest:** zero accounts, ads or telemetry; the only automatic request is the startup GitHub Releases update check (`--tray` and `--skip-update-check` skip it); network probes run only on click; failures are reported explicitly instead of being rolled into a false success.
- **First-run onboarding:** the **GUIDE QUICK START** window appears before the dashboard on first launch with a live **العربية / English** language switch, records completion in `settings.json`, and can be reopened from Health & Setup. The full **14-topic interactive guide** is also reachable there from **Open interactive guide (14 topics)**.
- **Bilingual:** live English (LTR) / Arabic (RTL) interface, including the interactive Quick Start Guide and the first-run welcome window.
- **Themed installer and mandatory updates:** every installer wizard page uses the NITRO TAC dark neon-emerald design; a newer GitHub Release opens a mandatory update window with full release notes and SHA-256 verification. When a matching delta patch exists, the update downloads and applies only changed files (see **Incremental patches in 3.2.0** below).
- **Incremental patches in 3.2.0:** releases publish `NITRO_TAC_<base>_to_<version>_patch.zip` (a `patch-manifest.json` plus changed files only) alongside the full installer, covering the **last three supported base versions**. The updater validates the archive SHA-256, manifest base/target versions, per-file sizes and hashes, rejects undeclared files, reserved marker files and unsafe paths, verifies every staged source file hash while applying, backs up replaced/removed files, rolls back on error, prevents double apply with a marker + executable version check, excludes concurrent updates with a named mutex, and relaunches the app. Older versions without a matching patch, or a patch that fails validation, fall back to the verified full installer with a clear message.
- **Single version source and QA gate (Phase 1 hardening):** `Directory.Build.props` is the only version definition. `scripts/get-version.ps1` reads it, `scripts/verify-version.ps1` blocks mismatched tags/csproj/installer/README/release notes, and `scripts/qa-release.ps1` runs the mandatory release gate (clean Release build, all tests, clean self-contained publish, installer, `SHA256SUMS.txt`, smoke launch) documented in [`docs/qa-checklist.md`](docs/qa-checklist.md).
- **3.3.1 fixes:** the 14-topic bilingual interactive guide removed by mistake in 3.3.0 is restored in Health & Setup; keymap verification now tolerates GameLoop's SQLite trigger injecting `RawInputOffset="0.000000"` (so apply and ready-keymap import no longer report a false `Keymap was written but could not be verified in Configs.db`); and the optional PUBG `Active.sav` path now reports truncated GVAS saves clearly, restores the latest valid local backup automatically, verifies `666` permissions, flushes PUBG with `am force-stop` + `sync` before closing the emulator, and hardens Undo to accept only valid backups.
- **3.3.2 fixes:** GameLoop 7.0.19.x TAC/GLABox builds are detected and handled, unified Apply now runs the atomic pre-write gate (closes GameLoop processes and service, polls up to 20 s, then checks `Configs.db`/`-wal`/`-shm` locks before any SQLite write), both display and keymap writes validate the database schema up front, safety backups rotate with at most three timestamped snapshots plus the legacy `.nitrotac.bak`, CPU/RAM history uses a bounded ring buffer, the diagnostics log rotates at 256 KB and is included in **Create log**, and loopback ADB discovery only trusts GameLoop-owned ports while still including verified legacy ports.
- **3.3.3 fixes:** temporarily locks the **Quad HD 2K** and **Ultra HD 4K** GameLoop Quality (clarity gear) options and the **Extreme HDR** Match/Lobby quality option with a localized **Coming Soon** label, tooltip and inline note; legacy saved/staged profiles reset locked values to Auto at the UI/apply boundary, and the planner plus queued `Active.sav` patch path refuse Extreme HDR. All other options and core mappings are unchanged.
- **3.3.4 fixes:** adds **Dynamic FPS Cap** (auto-lowers emulator FPS cap when CPU/GPU load exceeds 85% or frame time exceeds 20 ms) and **Process Priority Lock** (re-applies Above Normal/High priority to GameLoop processes on every apply cycle) in Boost Lab; adds **Safe Perspective Switch** with automatic backup/restore of display profile and keymap layout before changing Window aspect or canvas size; replaces `chmod 666` on PUBG `Active.sav` with `chmod 600` (attempts `run-as` first, then direct chmod as fallback).
- **3.3.41 fixes:** adds a light **snowfall visual effect** (60 non-interactive snowflakes with gentle drift through a `SnowCanvas` overlay on the main window). No changes to the update flow, installer, keymaps, or optimization logic; the bundled `com.tencent.ig.keymap.xml` asset is preserved intact.
- **3.3.42 fixes:** unifies vertical and horizontal scroll bars across WPF views with a thin dark-green neon-themed scrollbar and adds a dedicated **VERSION UPDATES** page to Health & Setup, loading documented GitHub Release history asynchronously with current-version highlighting and English/Arabic RTL-LTR support.
- **3.3.43 fixes:** styles WPF sliders with the app's dark-emerald track and green thumb; completes Arabic/English localization for the Display and Mouse & Keys controls; parses release notes by selected language, hides empty change categories, and omits releases with no documented summary or details. The 3.3.41 and 3.3.42 release notes are now documented in both languages.
- **2K / 4K and Gaming Resolution 2K fix in 3.3.0:** choosing Quality `Quad HD 2K` / `Ultra HD 4K` or the `Ultra HD 2K` resolution now writes explicit aspect-aware target dimensions (`resolution`, `landscape_size`, `landscape_render_wnd_size`) plus the clarity gear and PUBG `resolution=2` to `Configs.db`, so GameLoop creates a larger virtual display regardless of the selected Window perspective or Windows desktop size (for example 2K on 4:3 → 2560×1920, 4K on 4:3 → 3840×2880). GPU/Vulkan compatibility and desktop size are shown as warning/notes only, never as a silent downgrade. Window aspect and keymap fixes (4:3 calibration and legacy layout rebasing) are included.
- **Installer fix in 3.2.0:** Setup now always runs elevated (`UsePreviousPrivileges=no`), disables Inno's Restart Manager (the app hides in the tray and cancels WM_CLOSE), and stops any running `NitroTac.exe` in `PrepareToInstall` before replacing locked runtime DLLs such as `clrjit.dll` (`DeleteFile failed; code 5`).
- **Music playback fix in 3.2.0:** the bundled MP3 now plays through Windows MCI (`winmm.dll` `mciSendString`, `type mpegvideo`) instead of WPF `MediaPlayer`, which failed on machines without Windows Media Player (`Windows Media Player version 10 or later is required`).
- **Maximize fix in 3.2.0:** the custom-chrome window constrains `WM_GETMINMAXINFO` to the current monitor's work area, so a maximized window no longer extends behind the taskbar or past the screen edges.
- **Installer launch fixed in 3.1.2:** the post-install step now starts NITRO TAC through ShellExecuteEx with the `runas` verb instead of CreateProcess, so setups that run non-elevated (for example per-user maintenance over an older current-user install) raise the normal UAC prompt instead of failing with error 740, and the app is relaunched after silent updates as well.
- **Session Guard restore fixed in 3.1.3:** restoring mouse settings now verifies the actual Windows state by read-back instead of trusting `SPI_SETMOUSESPEED`'s return value (which can be `FALSE` even when the value is already active), so an already-restored session no longer stays pending or repeats the restore prompt on every launch.
- **Public releases in 3.2.0:** the repository is now public, so automatic update checks work without configuring `NITRO_TAC_GITHUB_TOKEN`. The optional `NITRO_TAC_GITHUB_TOKEN` support added in 3.1.1 (API asset URLs for private repositories) remains available.
- **Bundled background music:** an MP3 track shipped with the installer starts automatically when the app opens (not on `--tray`), loops quietly, and can be stopped/played or turned down from the sidebar and Health & Setup; the choice and volume are saved. In 3.2.0 playback uses Windows MCI instead of WPF `MediaPlayer`.

> [!IMPORTANT]
> Emulator `renderqualitylevel` / `contentscale`, clarity gear, or GameLoop's launch log are **never** treated as proof of HDR or 120 FPS inside PUBG. Verify in-game results in PUBG itself.

---

## Application Gallery

The gallery uses **existing project assets and real NITRO TAC 3.0 UI captures only**. No image was generated, recreated or mocked up for this README. Real captures that predate minor label refinements in the final build are marked as earlier-build captures; screens without a verified capture are listed as placeholders in [Screenshot Capture Status](#screenshot-capture-status).

### Real UI captures

#### Display & Graphics — Engine tab

<p align="center">
  <img src="docs/assets/screenshots/display-engine-tab.png" alt="Real NITRO TAC screenshot showing the Display and Graphics Engine tab with rendering API, anti-aliasing, DPI, GPU options and emulator CPU and RAM controls" width="100%">
</p>

*Real app screenshot (earlier NITRO TAC 3.0 build) — Engine tab: rendering API, Anti-Aliasing, DPI, GPU/compatibility options and emulator CPU/RAM allocation.*

#### Display & Graphics — Game tab, resolution panel

<p align="center">
  <img src="docs/assets/screenshots/display-game-resolution.png" alt="Real NITRO TAC screenshot showing the Resolution tiles, GameLoop Quality clarity gear dropdown and FPS cap" width="520">
</p>

*Real app screenshot (earlier NITRO TAC 3.0 build) — resolution tiles, GameLoop Quality (clarity gear) dropdown and FPS cap.*

#### Mouse & Keys — Perspective Profiles

<p align="center">
  <img src="docs/assets/screenshots/mouse-keys-profiles.png" alt="Real NITRO TAC screenshot showing Perspective Profiles with iPad, Normal and Competitive ready keymap layouts" width="100%">
</p>

*Real app screenshot (earlier NITRO TAC 3.0 build) — 20 ready layouts grouped as iPad / Normal / Competitive, each adapted from the 59-button GL FINAL keymap. This is a full-desktop capture; the Windows taskbar is visible.*

#### Quick Start Guide — Arabic (RTL)

<p align="center">
  <img src="docs/assets/screenshots/quick-start-guide-ar.png" alt="Real NITRO TAC screenshot showing the interactive Quick Start Guide in Arabic with right-to-left layout" width="100%">
</p>

*Real app screenshot (earlier 13-topic capture) — interactive Quick Start Guide in Arabic (RTL). The current build has 14 topics, adding the **Background & Tray** topic.*

<details>
<summary><strong>Illustrative artwork bundled with the app (not a screenshot)</strong></summary>

<br>

<p align="center">
  <img src="docs/assets/sidebar-art.jpg" alt="Illustrative cyber-soldier artwork shipped with NITRO TAC" width="300">
</p>

<p align="center"><em>Illustrative cyber-soldier artwork used in the app sidebar — artwork, not a UI screenshot.</em></p>

</details>

---

## Features (9 Screens)

| # | Screen | Main purpose |
| :-: | --- | --- |
| 1 | **Home (Dashboard)** | Live hardware telemetry, GameLoop detection, Session Guard badge and quick launch |
| 2 | **Display & Graphics** | Game, Engine, Window and Overlay tabs plus the single unified Apply |
| 3 | **Device Profile** | Certified and custom Android device profiles for GameLoop |
| 4 | **Mouse & Keys Alignment** | Windows pointer tuning and 59-button GL FINAL layout editor |
| 5 | **Boost Lab & Session Guard** | Read-only diagnostics, safe session tuning and crash-safe recovery |
| 6 | **Network** | Opt-in latency probes, DNS cache flush and adapter summary |
| 7 | **Storage & Fast Import** | Verified game-resource backups and guarded fast import |
| 8 | **PC Check & Readiness** | 13-point readiness scan, weighted score and report export |
| 9 | **Settings & About (Guide)** | Language, tray, shortcuts, GameLoop path override, Quick Start Guide, Background music and Application updates |

### 1. Home (Dashboard)

Live CPU/RAM/GPU telemetry, a 60-second smooth sparkline chart, GameLoop detection status, Session Guard badge, auto-recommended profile, and a quick launcher for PUBG Mobile Global, Flash and CODM.

### 2. Display & Graphics

Strictly separated controls with four tabs: **Game**, **Engine**, **Window** and **Overlay**.

| Tab | Scope | Key controls |
| --- | --- | --- |
| **Game** | Emulator display profile + PUBG in-game targets | **RESOLUTION** tiles (`SD 720P`, `HD 1080P`, `Ultra HD 2K`) with a Vulkan/GPU compatibility warning; **GRAPHICS QUALITY** emulator profile (`Auto` / `Smooth` / `Balanced` / `HD`); **PUBG GRAPHICS** in-game targets; GameLoop FPS cap |
| **Window** | Game perspective / aspect + keymap preview | `Auto`, aspect cards (`4:3`, `16:10`, `16:9`, `21:9`, `3:2`), 20 ready sizes (iPad / Normal / Competitive), manual width×height, non-interactive adapted 59-button GL FINAL preview |
| **Engine** | Rendering, GPU and emulator allocation | Rendering API (`Auto` / `OpenGL+` / `Vulkan`), Anti-Aliasing, DPI, Windows high-performance GPU preference, GPU/compatibility options, **EMULATOR CPU & RAM** allocation sliders |
| **Overlay** | Draggable live HUD | CPU / RAM / Session Guard overlay, opacity and size controls, zero game DLL hooking or injection |

**Game tab.** **RESOLUTION** shows only the real GameLoop PUBG options (`SD 720P`, `HD 1080P`, `Ultra HD 2K`); GPU/Vulkan compatibility is displayed as a warning and the selected resolution is still applied. **GRAPHICS QUALITY** is the GameLoop emulator profile only (`Auto` / `Smooth` / `Balanced` / `HD`). **PUBG GRAPHICS** holds the two in-game targets (`Combat` quality and `Frame Rate` from PUBG's own Customize menu, 2×2 Match/Lobby pickers, live **Read from PUBG** values) and stays separate from emulator graphics. Changing the resolution tile resets the clarity gear to Auto so the two selectors never contradict each other.

**Window tab.** Selects the game perspective: `Auto` (recommended aspect for the device profile), the supported aspect cards (`4:3`, `16:10`, `16:9`, `21:9`, `3:2`), 20 ready window sizes grouped as iPad / Normal / Competitive profiles, and a manual width×height option, with a non-interactive preview of the adapted 59-button GL FINAL keymap. Sizes without a GameLoop aspect preset (1720×1440, 2340×1080, 2400×1080) show a warning and leave GameLoop's aspect untouched while the keymap still adapts to them; button editing happens in **Mouse & Keys** (see 4).

**Engine tab.** Holds the emulator rendering API (`Auto` / `OpenGL+` / `Vulkan`), Anti-Aliasing, DPI, Windows high-performance GPU preference, GPU/compatibility options (GameLoop render optimization, local shader cache, disable fullscreen optimizations) and the **EMULATOR CPU & RAM** allocation sliders with host-headroom warnings. Engine process priority, CPU affinity and session tuning are intentionally **not** duplicated here — they live in Boost Lab.

**Overlay tab.** Hosts a draggable live HUD overlay (CPU / RAM / Session Guard) with opacity 30–100% and size 50–200% controls. It uses zero game DLL hooking or injection.

**Unified Apply.** Every change updates a **live diff preview** (old → new) and compatibility warnings; the bottom-bar **Apply optimization** is the single unified Apply for all pages. It shows a final review dialog, fully closes GameLoop, applies and verifies Display + Window aspect + PUBG profile + keymap, and restarts GameLoop (or PUBG if it was running).

<details>
<summary><strong>Game tab — quick presets, clarity gear, virtual display sizing and FPS cap</strong></summary>

<br>

- **Quick presets:**
  - **Competitive · 1080p · Smooth · 120 FPS**
  - **Balanced · 1080p · HD · High**
  - **Cinematic · 2K · HDR · 120 FPS**
  - **Ultra · 2K · Ultra HDR · 120 FPS**

  Quick presets never expose 4K and never change engine settings.

- **GameLoop Quality clarity gear:** can also be overridden manually (`Auto` / `Full HD 1080p` / `HD+ 900p` / `HD 720p`); `Ultra HD 4K` and `Quad HD 2K` are temporarily locked and labelled **Coming Soon** until they apply reliably inside the game.
- **Clarity mapping in `Configs.db`:** `1 = 4K`, `2 = 2K`, `3 = 1080p`, `4 = 900p`, `5 = 720p`.
- **2K / 4K virtual display sizing:** the target is derived from the explicit Quality gear (4K/2K/…) or base resolution and adapted to the Window aspect (2K 16:9 → 2560×1440, 2K 4:3 → 2560×1920, 4K 4:3 → 3840×2880). Those dimensions are written explicitly to `resolution`, `landscape_size` and `landscape_render_wnd_size` alongside the clarity gear and PUBG Gaming Resolution (`resolution=2` for 2K/4K), so GameLoop creates a virtual display of that size and the emulator renders larger. GPU/Vulkan compatibility is a warning only.
- **Desktop note:** when the target exceeds the current Windows desktop, the tool explains that the emulator virtual display and game still run at the requested size while the visible host window remains bounded by the desktop area. GameLoop's log may report a lower `max clarity` hint; the tool verifies the requested clarity gear and the actually created virtual-display size instead of treating that hint as a clamp.
- **GameLoop FPS cap:** staged with the Game tab and written as `frame_rate`.

</details>

<details>
<summary><strong>PUBG in-game targets — honest scope, manual path and experimental ADB sequence</strong></summary>

<br>

**Honest scope.** The emulator layer (render resolution, clarity gear, DPI, FPS cap, render API `Auto` / `OpenGL+` / `Vulkan`, GPU preference, GameLoop PUBG profile) is written to GameLoop. Emulator `renderqualitylevel` / `contentscale` or the launch log is **never** treated as proof of HDR or 120 FPS inside PUBG — verify that in PUBG itself.

**Manual path.** PUBG's in-game graphics/frame-rate targets live in `Active.sav` inside the emulator. The safe manual path remains: PUBG → Settings → Graphics → Graphics Preference = Customize → Combat (and `Manual Adjust` if `Smart Adjust` is shown), pick the preset and Frame Rate, then tap the yellow **Apply** button.

**Experimental ADB path (opt-in, inside unified Apply).** If PUBG in-game ADB apply is enabled, it is part of the same unified Apply:

- If GameLoop/PUBG is open, the game is stopped, patched, relaunched and re-read.
- If GameLoop was closed, the patch is queued and applied when you press **Launch PUBG Mobile**.

When explicitly opted in, the experimental ADB path runs in this safe order inside unified Apply:

1. GameLoop is fully closed and emulator settings are written first.
2. PUBG is relaunched and the tool waits for the ADB bridge.
3. PUBG is stopped and a timestamped backup is created under `%APPDATA%\NITRO_TAC\backups\pubg-ingame`.
4. Only the known `IntProperty` values are patched in place.
5. The guest filesystem is flushed (`sync`) before and after writing.
6. Byte-exact read-back verification runs.
7. PUBG is relaunched and the save is re-read.
8. Success is reported **only** when the post-launch read-back confirms all four values persisted; otherwise the result explicitly says **NOT applied** and still requires visual confirmation in PUBG.

**Read from PUBG** and **Undo last in-game apply** remain available. Editing a game save is experimental and at your own risk.

**Post-relaunch log verification.** After relaunch the tool reads GameLoop's own `GameLoopEmulator.log` (read-only) and reports whether the virtual display, clarity gear, renderer, launch-injected `renderqualitylevel` and `contentscale` (plus guest `PubgmLaunchLab` injection when logged) actually logged match the profile.

</details>

**Configs.db and profiles.** Apply writes verified GameLoop 7.x semantics with transaction + read-back verification and refuses to write while GameLoop is still running. Old saved profiles are migrated by schema version to their preset geometry, DPI, Anti-Aliasing, FPS overlay, automatic backup and one-click restore. See [Configs.db Reference](#configsdb-reference) for the full key list and rules.

### 3. Device Profile

Certified device models with publicly documented real specs — **REDMAGIC 9 Pro**, **ASUS ROG Phone 6 / 8 Pro**, **Galaxy S24 Ultra**, **OnePlus 12**, **Galaxy Tab S9 Ultra** — shown with model number, board, chipset, physical cores/RAM and a spec note.

A **custom device** form (Manufacturer / Model / Board required, optional name, chipset and spec note) saves profiles locally in `custom_devices.json`; profiles can be reused, copied from any certified model, or deleted.

CPU cores and RAM are adjusted in **Display & Graphics → Engine** (the device still carries its recommended allocation and is staged with the unified Apply). Apply verifies the registry write via read-back and syncs `Configs.db` (with its own read-back); **Undo** re-applies the previous saved device profile.

### 4. Mouse & Keys Alignment

Real Windows **Enhance Pointer Precision** toggle and pointer speed (1–20) via `SystemParametersInfo`, plus the **Window layout editor** (**Perspective Profiles**).

It always edits the Window profile currently selected in **Display & Graphics → Window**. Every profile is seeded with a **59-button ready layout derived from GL FINAL** (`com.tencent.ig.keymap.xml`), adapted horizontally per aspect:

- **16:9** is the exact base map.
- **Narrower aspects** pull interior keys toward the center.
- **Wider aspects** spread them.
- Intentional stacked keys — such as the medicine wheel and Z/L — stay stacked.

Drag any pin to fine-tune it (auto-saves), or use **Save layout**, **Revert to original** (per profile), **Restore my original layout** (restores the original GameLoop keymap + aspect from the automatic one-time backup and the local active layout), HUD reference image, and JSON export/import. **Preview is in Display & Graphics → Window.**

Layout changes are saved locally and **only** written to GameLoop's `Configs.db` by the bottom-bar **Apply optimization**: it upserts the transformed keymap XML, points the active keymap mode at it and verifies read-back. Aspect is written only when the selected Window size matches a GameLoop aspect preset; unsupported sizes (1720×1440, 2340×1080, 2400×1080) keep the same adapted keymap and leave the emulator aspect untouched.

A compact **Ready Keymap** card keeps the base GL FINAL import as a manual fallback (atomic, one-time `.nitrotac.bak`, read-back verified; bundled keymap seeded into `%APPDATA%\NITRO_TAC\keymaps`).

### 5. Boost Lab & Session Guard

**Frame stability & stutter diagnostics (read-only):** free RAM, active power plan, monitor refresh, Windows Game Mode, Game DVR background capture, system-drive HDD/SSD seek penalty, running GameLoop processes, top memory consumers, and optional suggestions for OBS/Discord/Chrome friendly modes, low RAM or HDD installs.

**Honest limits:** never disables Windows Security/Defender, never adds exclusions, no game injection, no kernel drivers, and CPU/GPU temperatures are not read.

**Session tuning and guards**

- **Engine priority:** `Above Normal` / `High` / `Normal`.
- **CPU affinity:** optional custom logical-CPU mask.
- **Session power plan selection:** High Performance or Ultimate Performance — an installed Ultimate plan is reused, never duplicated, and missing High Performance falls back to Ultimate.
- High Performance power plan + EcoQoS anti-throttling.
- Mouse acceleration disable; OBS-friendly mode.
- High-resolution 1 ms timer (honest failure reporting if `timeBeginPeriod` fails).
- **Automated cache scanner & safe cleaner:** GameLoop cache + `%TEMP%` + Windows Temp; never Prefetch.
- **Firewall status:** status readout and a button that opens Windows Firewall settings (NITRO TAC **never** disables Windows Firewall).
- **Auto-start blocking** with backup/restore.
- **Session Guard:** crash-safe recovery journal (`%APPDATA%\NITRO_TAC\session_guard_journal.json`) that restores only the tweaks it actually changed.

Priority, CPU-affinity and power choices persist to `settings.json` and are picked up by both **Tune running engines** and the unified Apply. **Low Input Delay** runs through the same unified apply pipeline as Display (profile + restart + verified log check), never bypassing it.

### 6. Network

Opt-in ICMP latency probes to routing nodes, DNS cache flush (asynchronous, timeout-protected subprocess), and an adapter summary. Network probes only run when you click them.

### 7. Storage & Fast Import

Create SHA-256 verified backups of game resource folders with a manifest, file-level integrity verification, and fast-import that copies only manifest-listed entries with per-file path-traversal guards and post-copy SHA-256 verification.

### 8. PC Check & Readiness

A 13-point readiness scan running off the UI thread with a weighted 0–100 score and TXT/JSON report export. Security features (HVCI/VBS) are reported for transparency, never recommended to disable; power-plan detection matches by GUID rather than localized display name.

### 9. Settings & About (Guide)

The UI page title is **Health & Setup**. It provides:

- Live **Arabic (RTL) / English (LTR)** switcher.
- Auto-backup toggle.
- Tray/sign-in behavior.
- **Desktop game shortcut** — creates a PUBG MOBILE shortcut that launches the game directly via `GameLoopLauncher.exe --from "2" --launch-pkg-name "com.tencent.ig" --launch-proc-name "GameLoopEmulator.exe"` with the real game icon, skipping the GameLoop Market UI.
- Manual GameLoop path override.
- App data folder shortcut.
- **14-topic interactive guide** — **Open interactive guide (14 topics)** opens the bilingual walkthrough (restored in 3.3.1 after being removed by mistake in 3.3.0).
- **Open GUIDE QUICK START** button to reopen the first-run onboarding welcome window at any time.
- **Background music** card — Stop/Play toggle plus **− / +** volume buttons (10% steps).
- **Application updates** card — shows the installed version, explains the startup update check, and provides **Check for updates**.

**Background music.** NITRO TAC bundles one MP3 track (`sound/PUBG-Mobile_-Main-Theme-_-PUBG-Mobile-Theme.mp3`, published to `Assets\Audio\pubg-theme.mp3` inside the payload) and plays it through Windows MCI (`winmm.dll` `mciSendString` with `type mpegvideo`) without adding third-party libraries or requiring Windows Media Player. When the app opens normally — including right after installation — playback starts automatically and loops. When `--tray` startup is used, playback stays silent until you press Play. The left sidebar has a compact **Music** card with **Stop/Play**, **−** (volume down), and **+** (volume up); Health & Setup has the same controls with a status line showing the current volume. Volume changes in 10% steps and is clamped to 0–100%. If the audio file is missing, the controls report it as unavailable and the rest of the app keeps working. Playback state and volume are stored as `musicPlaybackEnabled` and `musicVolume` in `%APPDATA%\NITRO_TAC\settings.json` (defaults: enabled, 45%).

**GUIDE QUICK START (first run).** Shown before the main dashboard on the first normal launch (skipped by `--tray` startup). It welcomes the user, explains how to use NITRO TAC, lists ordered initial setup steps, states Windows/UAC/GameLoop requirements and permissions, and highlights warnings before applying settings. A header button switches the language live (**العربية / English**) and saves the choice to `settings.json`. **CONTINUE** enters the dashboard, **SKIP GUIDE** (or closing the window) also marks it complete, and completion is persisted as `quickStartGuideCompleted` in `%APPDATA%\NITRO_TAC\settings.json`.

**Mandatory update window.** On a normal launch NITRO TAC checks the latest GitHub Release in the background (not on `--tray` or with `--skip-update-check`). If an update check fails or is offline, the app continues normally. When a newer version is confirmed, a themed modal **UPDATE REQUIRED** window opens with the current and new versions, release metadata (including update type, package name, download size, full installer size when a patch is available, and verification method), the full Markdown release notes rendered bilingually with RTL support, and a **DOWNLOAD & INSTALL UPDATE** button.

- **Incremental patch available** (for example 3.1.3 → 3.2.0): the window shows **INCREMENTAL PATCH** and downloads `NITRO_TAC_<base>_to_<version>_patch.zip`, verifies its **SHA-256** against `SHA256SUMS.txt`, extracts and validates `patch-manifest.json` (base/target versions, per-file size and hash, no undeclared files, no unsafe paths), and checks every target path stays inside the install directory. The hidden PowerShell apply script then waits for the process to end, checks an apply marker and the executable version to prevent double apply, acquires a named mutex to exclude concurrent updates, verifies each staged source file hash, backs up replaced/removed files to `_backup`, copies changed files with retries, removes obsolete files, restores originals and deletes newly added files on rollback, logs to `%LOCALAPPDATA%\NITRO_TAC\updates\patch-apply.log` and relaunches NITRO TAC. User files outside the manifest are never touched.
- **No matching patch or invalid patch** (for example 3.0.1 → 3.2.0): the window shows **FULL INSTALLER** and downloads the installer, verifies **SHA-256** against `SHA256SUMS.txt` before running anything, then launches the silent installer (preserving the existing install folder when `unins000.exe` is present) and exits so Setup can relaunch the app. If a matching patch fails preparation/validation, the update window automatically switches to the verified full installer with a clear message.
- Closing the window is blocked; **EXIT NITRO TAC** remains available.

> [!NOTE]
> The updater reads `https://api.github.com/repos/Nitrodz00/NITRO-TAC/releases/latest`. The repository is public as of 3.2.0, so update checks work without a token. For private forks or testing, `NITRO_TAC_GITHUB_TOKEN` adds authentication, and `NITRO_TAC_UPDATE_API_URL` overrides the release API URL.

**Quick Start Guide.** 14 bilingual (English / Arabic RTL) topics with a procedural 2.5D stage on a themed grid, icon navigation, progress pager and always-visible PRO TIP bar, with explanations in a properly bounded scroll area so nothing is clipped. It covers every current screen and field: the four Display tabs, Engine CPU/RAM + GPU options, certified/custom devices, Mouse & Keys layout editor, Boost Lab diagnostics, Session power plan (High Performance / Ultimate Performance) and honest limits, unified Apply flow, the experimental in-game ADB path, and a dedicated **Background & Tray** topic explaining that X hides the app to the system tray, the first-run balloon reminder, double-click restore, tray menu actions and full Exit.

### Close GameLoop

**Close GameLoop** (top bar) performs a complete shutdown with **no PowerShell or console window**:

1. Graceful window close.
2. Terminate every GameLoop-related process — GameLoop, Launcher, Emulator, `GameLoopService`, `GLABoxSVC`, `GLABoxHeadless`, `GLABoxManage`, Android/Cef helpers, etc.
3. Stop the `GameLoopService` Windows service — re-elevates the same hidden `NitroTac.exe --elevated-cleanup` worker, so only the Windows UAC prompt appears.
4. Rescan and report exactly what, if anything, is still running.

A stale or empty saved GameLoop folder override is automatically discarded so detection never points at an old version.

---

## Unified Apply & Safety Flow

Unified Apply is the single path that writes GameLoop changes from the bottom bar. It keeps emulator writes, aspect/keymap updates, restart behaviour and the optional experimental PUBG save patch in one reviewed sequence.

```mermaid
flowchart TD
    A["Click Apply optimization"] --> B["Final review dialog"]
    B --> C["Fully close GameLoop"]
    C --> D["Write emulator settings to Configs.db<br/>transaction + read-back verification"]
    D --> E["Apply and verify Window aspect, PUBG profile<br/>and 59-button GL FINAL keymap"]
    E --> F{"In-game ADB apply enabled?"}
    F -->|"No"| G["Restart GameLoop, or PUBG if it was running"]
    F -->|"Yes (experimental)"| H["If GameLoop or PUBG is open: stop game, patch,<br/>relaunch and re-read inside the same unified Apply.<br/>If GameLoop was closed: queue patch for Launch PUBG Mobile."]
    H --> I["Relaunch PUBG and wait for ADB bridge, stop PUBG,<br/>timestamped backup under %APPDATA%/NITRO_TAC/backups/pubg-ingame"]
    I --> J["Patch only known IntProperty values in place,<br/>guest sync before and after, byte-exact read-back"]
    J --> K["Relaunch PUBG and re-read the save"]
    K --> L{"All four values persisted<br/>after launch?"}
    L -->|"Yes"| M["Report success, then read GameLoopEmulator.log<br/>read-only to compare logged values"]
    L -->|"No"| N["Report NOT applied, visual confirmation<br/>in PUBG still required"]
    G --> O["Done"]
    M --> O
    N --> O
```

---

## Configs.db Reference

Apply writes verified GameLoop 7.x semantics into `Configs.db` only after GameLoop is fully closed, with **transaction + read-back verification of every write**, honest failure reporting when a target is not writable, and a refusal to write while GameLoop is still running (so it cannot overwrite the settings on exit).

| Key / target | Purpose | Rules and notes |
| --- | --- | --- |
| `landscape_render_wnd_size` | Virtual display window size | Written explicitly with the aspect-adapted target size (transaction + read-back verification) |
| `resolution` / `landscape_size` | Emulator render resolution | Written explicitly with the same aspect-adapted target size (from the resolution tile or Quality gear, e.g. 2K 4:3 → 2560×1920) so GameLoop creates the virtual display at that size |
| `clarity` | GameLoop Quality clarity gear | `1 = 4K`, `2 = 2K`, `3 = 1080p`, `4 = 900p`, `5 = 720p`; manual override or Auto from the resolution tile |
| `frame_rate` | GameLoop FPS cap | Emulator-side frame cap, separate from PUBG in-game targets |
| `aspect_ratio` | Game perspective / aspect | Written only when supported; unsupported sizes (1720×1440, 2340×1080, 2400×1080) leave GameLoop's aspect untouched |
| `gameloop.game_display.profile.pubgm_global` | GameLoop PUBG Global display profile | Emulator profile only (`Auto` / `Smooth` / `Balanced` / `HD`) |
| Keymap XML + active keymap mode | Edited 59-button GL FINAL layout | Upserted transformed XML, active mode pointed at it, read-back verified; aspect only when the Window size matches a GameLoop aspect preset |

- **Profile migration:** old saved profiles are migrated by schema version to their preset geometry, DPI, Anti-Aliasing, FPS overlay, automatic backup and one-click restore.
- **Desktop note / virtual display:** when the requested size exceeds the Windows desktop, the tool explains that `Configs.db` is written explicitly with the target size (Quality gear + Gaming Resolution) so GameLoop creates the virtual display at that size; only the visible host window is bounded by the desktop area.
- **Post-relaunch verification:** the tool reads `GameLoopEmulator.log` (read-only) and reports whether the virtual-display size, clarity gear, renderer, launch-injected `renderqualitylevel` and `contentscale` (plus guest `PubgmLaunchLab` injection when logged) actually logged match the profile. A lower GameLoop `max clarity` hint is mentioned as a note but does not override a correctly created virtual display.
- **PUBG in-game targets:** PUBG's in-game graphics/frame-rate values live in `Active.sav` inside the emulator and are changed only by the explicit opt-in experimental ADB path described under [Display & Graphics](#2-display--graphics).

---

## Safety & Clean-Room Principles

- **Zero subscriptions, zero accounts, zero ads, zero telemetry.** The only automatic request is a GitHub Releases update check on normal startup (`--tray` and `--skip-update-check` skip it, and failures never block the app); network probes only run when you click them.
- **Zero DLL injection, zero process memory hooking, zero unsigned Ring0 kernel drivers.** Game-private paths (`/data/data`) stay untouched (unrooted shell cannot reach them), and no root/run-as bypass is attempted. The only save-file edit is the explicit **opt-in experimental** in-game ADB option in Display (integrated into unified Apply: close → emulator writes → relaunch → stop PUBG → backup → patch known values in place → guest `sync` → byte-exact read-back → relaunch → re-read with mandatory post-launch confirmation; Undo available). Emulator-layer tuning uses only GameLoop's own settings, `Configs.db` and user-level Windows APIs.
- **Verified user-level changes.** Changes go through Windows user-level APIs and GameLoop's own configuration files/ADB tool, with atomic JSON backups, `.bak` copies where relevant, SQLite transactions, and read-back verification.
- **Single-instance and subprocess discipline.** The single-instance guard (`Local\NitroTac_SingleInstance_v1`) prevents concurrent instances from racing on `Configs.db`; external subprocesses run through a shared runner with stdout/stderr draining and hard timeouts.
- **Safe filesystem boundaries.** File operations (cache cleanup, backup deletion, fast-import) are restricted to safe, validated roots, and backup import refuses manifest entries that escape the backup/destination folders.
- **Graceful shutdown first.** Process termination is confirmed and graceful first (close window, then kill only after timeout).
- **Legacy benchmark preserved.** The previous C++17 OpenGL GPU benchmark project is preserved untouched inside `legacy-benchmark/`.

---

## Architecture (Honest)

NITRO TAC uses a **service-layer architecture, not a strict MVVM framework**. WPF views are code-behind files that call shared services through `AppContextState`.

- **`NitroTac.Core`** — models + services: JSON store, telemetry, GameLoop detection, display/device config, keymap import, ADB, session guard, backups, PC check, network, localization, update checking and verified installer downloads (`UpdateService`).
- **`NitroTac.App`** — WPF shell with a shared application state (`AppContextState` in `ViewModels/`) and per-screen views (code-behind + one shared `ApplyUnifiedOptimizationAsync` pipeline driven by the bottom-bar **Apply optimization** button).
- **`tests/NitroTac.Tests`** — self-contained console test runner (no external test framework); see [Tests](#tests) for coverage.

```mermaid
flowchart LR
    subgraph AppLayer["NitroTac.App - WPF shell"]
        Views["Per-screen views<br/>(code-behind)"]
        State["AppContextState<br/>(ViewModels/)"]
        Pipeline["ApplyUnifiedOptimizationAsync<br/>(bottom-bar Apply optimization)"]
    end
    subgraph CoreLayer["NitroTac.Core - models and services"]
        Services["JSON store, telemetry, GameLoop detection<br/>display/device config, keymap import, ADB<br/>session guard, backups, PC check<br/>network, localization, updater"]
    end
    Tests["tests/NitroTac.Tests<br/>(console runner)"]
    Disk[("%APPDATA%/NITRO_TAC<br/>settings, backups, keymaps, journal")]
    Emu[("GameLoop 7.x<br/>Configs.db, GameLoopEmulator.log")]
    Views --> State
    State --> Services
    Views --> Pipeline
    Pipeline --> Services
    Services --> Disk
    Services --> Emu
    Tests --> Services
```

---

## Tests

`tests/NitroTac.Tests` is a self-contained console test runner (no external test framework). The current runner reports **109 passed, 0 failed**.

> The original README listed 79 checks. Later additions covered Ultimate Performance plan reuse/normalization (81 checks), the updater (86 checks), music volume settings (87 checks), Session Guard mouse-restore read-back verification (88 checks), incremental patch parsing/download refusal/manifest and path validation (91 checks), and Phase 1 update-engine integration tests (96 checks): real PowerShell apply with changed/added/removed files, backups and user-file preservation; double-apply blocking; wrong base version, missing/tampered source, unsafe target paths and missing install directory; locked-file rollback deleting newly added files; rollback restoring removed files; concurrent-apply mutex exclusion; and multi-base patch generation for three bases with matching-version selection. The updater coverage includes tag/version parsing and comparison, GitHub release JSON parsing, installer/checksum selection, incremental patch asset parsing and base-version matching, strict `SHA256SUMS.txt` parsing, and refusal of unverifiable releases/patches before any network call; patch coverage validates the manifest base/target versions, per-file sizes and hashes, zip-slip rejection, apply-script quoting and process wait; music coverage checks default playback, volume clamping, NaN/infinite fallback, and 10% up/down stepping; Session Guard coverage checks that already-matching mouse settings restore successfully instead of staying pending. All original coverage is preserved below.

<details>
<summary><strong>Full test coverage</strong></summary>

<br>

- Parsing.
- Configs (verified clarity/aspect/PUBG-profile mappings).
- Display/iPad separation.
- Render-mode mapping and stale-profile migration.
- GPU/compatibility option diffs.
- GameLoop log verification (including `gl_extra_data` injected tier and honest in-game note).
- Install-override validation.
- In-game target/frame-rate normalizers and preset catalog integrity.
- Certified device specs.
- Custom device save/reload/delete.
- Emulator CPU/RAM allocation diffs.
- Persisted engine-priority/logical-CPU settings and mask parsing.
- Read-only frame-stability analysis.
- Direct-launch args & process coverage.
- Subprocess timeout/pipe handling.
- Bundled keymap seeding.
- Backups (manifest-only import + post-copy hash).
- Keymap import.
- Session guard restore.
- Safety guards (firewall never disabled, preview diff ignores removed controls).
- Localization parity (including the new Window / Engine / Device / Boost Lab keys).
- GUID-based power-plan detection.
- Telemetry.
- PUBG GVAS save codec (synthetic round-trip, in-place patch, rejection of truncated/ambiguous/out-of-range input, HDR+120 → Smooth+120 with no leftover quality, full graphics × frame-rate transition matrix).
- Keymap stored-XML semantic equivalence: tolerates GameLoop's `glsuite_keep_camera_offset` trigger injecting `RawInputOffset="0.000000"`, including a real SQLite trigger database test for both profile apply and ready-keymap import, while rejecting real coordinate or name changes.
- Graphics tier catalog.
- Resolution-vs-quality independence and quick presets (no 4K, emulator/Auto quality decoupled).
- Real GameLoop resolution options and 2K compatibility gating.
- Window selection (Auto/aspect/ready-size/manual, unsupported-aspect warnings, persistence and migration).
- Unified planner live diff/warnings/PUBG request.
- Separate Match/Lobby apply requests.
- The 3-category / 20-profile catalog with GameLoop aspect compatibility.
- 59-button GL FINAL ready layouts (identity at 16:9, aspect adaptation, stacked keys preserved).
- XML transform (header, normalized coordinates, MacroInst/KeyMouseSlidePoints, untouched relative attributes, custom overrides).
- Configs.db profile apply for every profile (keymap row, mode switch, aspect only when supported, resolution/clarity/frame untouched).
- Original backup / repeatable restore.
- Missing-DB honesty.
- Independent per-profile persistence / revert / active-backup restoration.
- Ambiguous GameLoop process classification.
- Launch-arg/icon path sanitization.
- Desktop-shortcut name validation.
- JSON store path-traversal rejection and concurrent atomic saves.
- Tampered backup deletion protection.
- Duplicate manifest rejection and partial-backup cleanup.
- Malformed keymap sanitization.
- Failed-restore Session Guard journal retention.
- Unknown window-profile Auto fallback.
- PUBG backup pointer containment.
- Ultimate Performance plan reuse without duplication and duplicated-GUID normalization.
- Updater: tag/version parsing, formats and comparisons; GitHub release parsing (installer/checksum/patch asset selection, draft/prerelease rejection); mandatory update evaluation; strict `SHA256SUMS.txt` line parsing; refusal of releases without a verifiable installer or patch before any network call; incremental patch matching by base version.
- Incremental patches: manifest base/target version validation, per-file size and SHA-256 verification, undeclared file rejection, zip-slip path rejection, and apply-script quoting/process wait generation.
- Update engine integration (Phase 1): real apply with backups and user-file preservation, double-apply prevention via marker/version, wrong base/target and hash mismatch rejection, unsafe/absolute target path rejection, locked-file and removed-file rollback, concurrent-apply mutex exclusion, and three-base patch generation with `UpdateService` base-version selection.
- Music settings: playback enabled by default, default volume, clamping of out-of-range/NaN/infinite values, and 10% volume stepping.
- Session Guard: mouse restore read-back verification when current Windows settings already match the journal snapshot.

</details>

An opt-in live mode is available:

```powershell
dotnet run --project tests\NitroTac.Tests\NitroTac.Tests.csproj -c Release --no-build -- --live-adb [--apply] [--undo]
```

---

## Build & Run

Requirements: Windows x64 and the **.NET 8 SDK** to build; **Inno Setup 7 or 6** (`ISCC.exe`) to compile the installer. The published installer is self-contained and bundles the .NET 8 runtime, libraries, native SQLite dependency and app resources — end users do not need a separate runtime install or ZIP extraction.

```powershell
# Build + run tests (console runner)
dotnet build NITRO_TAC.slnx -c Release
dotnet run --project tests\NitroTac.Tests\NitroTac.Tests.csproj -c Release --no-build

# Full mandatory release gate (version check, build, tests, clean publish,
# installer, SHA256SUMS.txt, smoke test) -> docs/qa-checklist.md
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\qa-release.ps1
```

Or simply double-click `build.bat`, which reads the version from `Directory.Build.props`, builds the solution, runs the console tests, republishes the self-contained payload, locates Inno Setup and compiles `installer\NITRO_TAC.iss`.

**Single version source.** `Directory.Build.props` holds the only `<Version>` definition. Scripts and the installer never hardcode a version: `scripts/get-version.ps1` reads it, `installer\NITRO_TAC.iss` fails unless `/DMyAppVersion`, `/DMyAppShortVersion` and `/DMyAppVersion4` are supplied, and `scripts/verify-version.ps1` rejects mismatches between the tag, project files, installer, README and release notes. Running `ISCC.exe` directly therefore needs the defines, for example:

```powershell
$v = (.\scripts\get-version.ps1).Trim()
& "C:\Program Files\Inno Setup 7\ISCC.exe" "/DMyAppVersion=$v" "/DMyAppShortVersion=$v" "/DMyAppVersion4=$v.0" installer\NITRO_TAC.iss
```

**Installer:** `NITRO_TAC_3.3.3_Setup.exe` installs to the user-selected folder, creates Desktop and Start Menu shortcuts, registers a standard Windows uninstaller, and launches NITRO TAC elevated after both interactive and silent setups (ShellExecuteEx with `Verb: "runas"`, so a non-elevated per-user setup raises UAC instead of failing with error 740). Setup always runs elevated (`UsePreviousPrivileges=no`), disables Inno's Restart Manager (`CloseApplications=no`) and stops any running `NitroTac.exe` in `PrepareToInstall` before replacing locked runtime DLLs. All wizard pages use the dark neon-emerald NITRO TAC theme (`WizardStyle=modern dark hidebevels includetitlebar`, custom background/side images and the app icon); **English** and **Arabic** setup languages are offered. Both installer and application request Administrator privileges through standard UAC (`requireAdministrator`); shortcuts therefore trigger the normal UAC prompt on later launches. The installer is not commercially code-signed, so Windows SmartScreen may show a warning.

**Release automation:** pushing a `v*` tag triggers `.github/workflows/release.yml`, which verifies the tag against `Directory.Build.props` (`scripts/verify-version.ps1`), runs the mandatory QA release gate (`scripts/qa-release.ps1`), checks out the **last three semver tags** before the new tag, publishes each previous payload and generates all incremental patches in one run (`scripts/make-patch.ps1 -BasePayloads` → `NITRO_TAC_<base>_to_<version>_patch.zip`) with `patch-manifest.json`, hashes the installer and every matching patch into `SHA256SUMS.txt`, requires `docs/release-notes/v$version.md`, and creates a GitHub Release with the installer, all patches, checksum file and detailed release notes. A version mismatch or any QA gate failure stops the workflow before publishing. See [`docs/qa-checklist.md`](docs/qa-checklist.md) for the gate and [`docs/phase-1-changes.md`](docs/phase-1-changes.md) for the Phase 1 change log.

**Release notes:** detailed bilingual notes for each release live in `docs/release-notes/` (for example [`docs/release-notes/v3.3.3.md`](docs/release-notes/v3.3.3.md)). GitHub Releases uses the same file as its release body, and the in-app mandatory update window renders it for users.

---

## Command-Line Options

| Command | Behaviour |
| --- | --- |
| `NitroTac.exe --tray` | Starts hidden in the notification area (and starts Session Guard if "Start guard at sign-in" is enabled). Skips the first-run guide and the startup update check. |
| `NitroTac.exe --skip-update-check` | Skips the startup GitHub Releases update check for this launch. |
| `NitroTac.exe --elevated-cleanup` | Internal hidden worker used by Close GameLoop for the UAC-protected service stop. |
| `NitroTac.exe --smoke-test` | Internal release-gate smoke mode: initializes the interactive guide window, builds the main window/tray hidden, skips guide/update/music/session recovery, closes itself with exit code 0 and writes nothing to `error.log`. It uses a separate single-instance mutex so it can run while a normal instance is open. |

---

## Repository Layout

| Path | Contents |
| --- | --- |
| `NITRO_TAC.slnx` | Solution containing the app, core library and test runner |
| `Directory.Build.props` | Single version source (`<Version>`), shared product metadata, .NET analyzers and Release symbol settings |
| `.editorconfig` | Keeps analyzers focused on correctness/security findings rather than style-only suggestions |
| `src/NitroTac.Core/` | Models and services (`net8.0-windows`), including `UpdateService` for GitHub release checks and SHA-256 verified installer/patch downloads, and `DeltaUpdateService` for patch manifest validation, target-path safety and rollback-capable apply-script generation |
| `src/NitroTac.App/` | WPF shell, views, code-behind, `AppInfo`, `GuideWindow` (14-topic interactive guide), `GuideQuickStartWindow`, `UpdateWindow`, `ReleaseNotesRenderer`, `ApplyUnifiedOptimizationAsync` pipeline and `app.manifest` (UAC `requireAdministrator`) |
| `src/NitroTac.App/Assets/` | App icon, hero banner, sidebar artwork and bundled GL FINAL keymap (`com.tencent.ig.keymap.xml`) |
| `src/NitroTac.App/Services/MusicPlayerService.cs` | Windows MCI (`winmm.dll`) wrapper for bundled background music (auto-play, loop, toggle, volume, graceful missing-file handling) |
| `sound/` | Source MP3 linked into the payload as `Assets\Audio\pubg-theme.mp3` |
| `tests/NitroTac.Tests/` | Self-contained console test runner |
| `installer/NITRO_TAC.iss` | Inno Setup script that builds `dist\NITRO_TAC_<version>_Setup.exe` from the self-contained payload; requires version defines |
| `installer/assets/` | Branded wizard background and side artwork used by the installer |
| `scripts/get-version.ps1` | Reads and validates the single version from `Directory.Build.props` |
| `scripts/verify-version.ps1` | Cross-file/tag version consistency gate |
| `scripts/qa-release.ps1` | Mandatory QA release gate (build, tests, publish, installer, SHA-256, smoke) |
| `scripts/make-patch.ps1` | Builds one or multiple `NITRO_TAC_<base>_to_<version>_patch.zip` files with `patch-manifest.json` by diffing published payloads |
| `legacy-benchmark/` | Previous C++17 OpenGL GPU benchmark project, preserved untouched |
| `docs/` | Project notes, QA checklist, Phase 1 change log, release notes in `docs/release-notes/`, and README image assets in `docs/assets/` |
| `.github/workflows/release.yml` | Tag-triggered version verification, QA gate, self-contained publish, multi-base incremental patch generation, installer build and release workflow |
| `replica/` | Brand and design-token reference files |
| `build.bat` | One-click build + test + self-contained publish + installer helper |

---

## Screenshot Capture Status

Existing real captures are included in the [Application Gallery](#application-gallery). Screens without a verified capture are left as explicit text placeholders below — **no generated or mocked-up image is used as a substitute**.

| Screen / view | Screenshot status |
| --- | --- |
| Home (Dashboard) | Placeholder — no current-build capture available in this repository |
| Display & Graphics — Game tab | Real capture: resolution panel (earlier 3.0 build) |
| Display & Graphics — Engine tab | Real capture (earlier 3.0 build) |
| Display & Graphics — Window tab | Placeholder — no current-build capture available |
| Display & Graphics — Overlay tab | Placeholder — no current-build capture available |
| Device Profile | Placeholder — no current-build capture available |
| Mouse & Keys Alignment | Real capture: Perspective Profiles (earlier 3.0 build) |
| Boost Lab & Session Guard | Placeholder — no current-build capture available |
| Network | Placeholder — no current-build capture available |
| Storage & Fast Import | Placeholder — no current-build capture available |
| PC Check & Readiness | Placeholder — no current-build capture available |
| Settings & About (Guide) | Real capture: 14-topic interactive guide in Arabic (earlier build) |
| GUIDE QUICK START (first-run) | Placeholder — no current-build capture available in this repository |
