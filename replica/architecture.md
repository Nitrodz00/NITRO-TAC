# Architecture — NITRO TAC 2.5 (.NET 8 WPF)

## Stack

| Layer | Choice | Why |
| --- | --- | --- |
| Desktop UI | C# / .NET 8 WPF | Dark neon-emerald dashboard, native RTL/LTR `FlowDirection`, animated hover/press button states, smooth gradient sparkline |
| Structure | Service Layer (`NitroTac.Core` + `NitroTac.App`) | Business logic testable without WPF; shared `AppContextState` plus a single `ApplyDisplayProfileAsync` pipeline used by Home, Display and the bottom bar. Code-behind views — not a strict MVVM framework. |
| Telemetry | `System.Diagnostics`, Win32 `GetSystemTimes`/`GlobalMemoryStatusEx`, PDH `\GPU Engine(*)\Utilization Percentage` | Real GPU utilization, no kernel drivers, works on Windows 10/11 |
| Storage | Local JSON in `%APPDATA%\NITRO_TAC\` (`System.Text.Json`) | Human-readable, atomic temp-file writes |
| Windows Tweaks | `HKCU\SOFTWARE\Tencent\MobileGamePC`, `...\GameLoop\Settings`, `UserGpuPreferences`, `SystemParametersInfo`, `powercfg.exe`, `SetProcessInformation`, `timeBeginPeriod`, Registry Run keys | Documented user-level APIs, all reversible via the Session Guard journal |
| GameLoop Data | SQLite (`Configs.db`) via `Microsoft.Data.Sqlite` 8.0.11 | Transactional updates + read-back verification (`clarity` 1=4K…5=720p, aspect enum 1–5, `gameloop.game_display.profile.pubgm_global`); keymap import with one-time `.nitrotac.bak` backup |
| Tests | Console runner `tests/NitroTac.Tests/Program.cs` (34 checks) | No external test framework dependency; runs via `build.bat` |
| Localization | Dictionary-based `LocalizationService` (`en` / `ar`) | Live switching + `FlowDirection`; EN/AR key parity verified by a test |

## Solution Layout

```
NITRO_TAC.slnx
src/
  NitroTac.Core/
    Models/     AppSettings, BackupRecord, DeviceProfile, DisplayProfile,
                KeymapLayout, SessionSnapshot, SystemReport, TelemetrySample
    Services/   BoostLabService, DeviceProfileService, DisplayConfigService,
                GameLoopAdbService, GameLoopConfigsDbService, GameLoopDetector,
                GameLoopDisplayMapping, GameLoopKeymapImportService, GameLoopLogVerifier, HardwareTelemetryService, JsonStore,
                LocalizationService, MouseAndKeymapService, NetworkOptimizerService,
                PcCheckService, PresetCatalog, SessionGuardService,
                StorageBackupService, SystemIntegrationService
  NitroTac.App/
    App.xaml / App.xaml.cs          (manual startup, --tray, --elevated-cleanup hidden worker, unhandled-exception dialog)
    MainWindow.xaml / .cs           (nav, tray, view cache, bottom apply bar)
    ViewModels/AppContext.cs        (shared state + apply pipeline)
    Themes/ Tokens.xaml, Controls.xaml
    Controls/SparklineControl.cs
    Views/ HomeView, DisplayView, DeviceView, MouseKeysView, BoostLabView,
           NetworkView, StorageView, PcCheckView, SettingsView,
           GuideWindow, HudOverlayWindow, NitroDialog
tests/NitroTac.Tests/Program.cs     (console test runner, 34 checks)
replica/                            (recon + architecture notes)
legacy-benchmark/                   (archived previous C++ OpenGL benchmark — untouched)
dist/                               (published executable)
```

## Key Safety Guarantees

1. **Atomic JSON writes:** write to `.tmp` then replace, so crashes never corrupt settings or the Session Guard journal.
2. **Restore only what changed:** `SessionGuardService` journals each tweak flag as it applies it. On stop, exit, or next launch after an unexpected crash, only tweaks that were actually changed are restored; failures are reported.
3. **Safe file operations:** cache cleanup rejects drive roots and system/profile roots; backup deletion requires `_nitro_manifest.sha256`; fast-import rejects overlapping backup/destination paths; integrity verification checks the manifest hash and every file's SHA-256 and line count.
4. **Graceful process handling:** GameLoop is closed via window-close first, then terminated only after a timeout; confirmation dialogs precede risky actions. The full Close GameLoop sweep also stops the SYSTEM-level `GameLoopService` Windows service by relaunching the same WinExe with the hidden `--elevated-cleanup` argument (only the UAC prompt appears — no PowerShell/console window) and rescans so nothing GameLoop-related is left in Task Manager. Display Apply aborts before writing if GameLoop is still running, so stale values cannot be written back on exit.
5. **No privileged hacks:** zero memory injection, zero kernel drivers, zero anti-cheat-risky hooking. Network probes are user-initiated only. PUBG's own in-game preset/FPS save (`Active.sav`) is never read or edited; verification uses GameLoop's own log read-only.
6. **Bilingual parity:** EN/AR key sets verified by a unit check (100% parity).

## Build & Verify

```powershell
dotnet build NITRO_TAC.slnx -c Release
dotnet run --project tests\NitroTac.Tests\NitroTac.Tests.csproj -c Release --no-build
dotnet publish src\NitroTac.App\NitroTac.App.csproj -c Release -r win-x64 --self-contained false -o dist
```
