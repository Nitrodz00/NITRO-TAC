# NITRO TAC Phase 1 Change Log

Phase 1 focused on version unification, the QA release gate, update/patch hardening with real tests, and targeted technical-debt cleanup. No existing feature or screen was removed. Version stays at the current `Directory.Build.props` value (`3.2.0`) until the user verifies the candidate build on their own machine.

## 1. Version unification

| File | Change | Reason |
| --- | --- | --- |
| `Directory.Build.props` (new) | Single `<Version>` source plus Company/Product/Authors; enables .NET analyzers (`8.0-minimum`), deterministic builds, and disables debug symbols in Release. | One authoritative version; analyzers catch common correctness bugs; Release payload must not contain `.pdb` files. |
| `.editorconfig` (new) | Disables style-only CA1822/CA1861 suggestions so analyzer warnings stay meaningful. | Keep the zero-warning Release gate focused on correctness/security. |
| `src/NitroTac.App/NitroTac.App.csproj`, `src/NitroTac.Core/NitroTac.Core.csproj` | Removed duplicated `<Version>`/`<Product>`/`<Authors>` properties. | Eliminate conflicting version definitions. |
| `src/NitroTac.App/AppInfo.cs` (new) | Exposes the runtime assembly version and display version. | UI no longer hardcodes `3.2.0` in titles/version labels. |
| `src/NitroTac.App/App.xaml.cs`, `MainWindow.xaml(.cs)`, `GuideQuickStartWindow.xaml(.cs)`, `SettingsView.xaml.cs`, `UpdateWindow.xaml(.cs)` | Version text/title now comes from `AppInfo`; XAML defaults decoupled from a specific version. Added `--smoke-test` startup mode and `CloseForSmokeTest()`. | Prevent version drift; provide a real launch/close smoke test for the QA gate. |
| `installer/NITRO_TAC.iss` | Removed hardcoded version fallbacks; compilation fails unless `MyAppVersion`, `MyAppShortVersion`, `MyAppVersion4` defines are supplied. | Installer cannot silently build with a stale version. |
| `build.bat` | Reads version from `scripts/get-version.ps1` and passes the three `/D` defines to ISCC. | Local build uses the single version source. |
| `scripts/get-version.ps1` (new) | Parses and validates the single `<Version>` value. | Shared version reader for scripts/CI. |
| `scripts/verify-version.ps1` (new) | Verifies expected tag, project files, installer defines, workflow version source, README heading/badge/download link, and release notes file. | CI/QA blocks mismatched versions. |

## 2. QA release gate

| File | Change | Reason |
| --- | --- | --- |
| `scripts/qa-release.ps1` (new) | Mandatory gate: version verification, zero-warning Release build, test summary parsing, self-contained `win-x64` publish, required payload assets, no `.pdb/.tmp/.part/.log/.cs/patch-manifest.json/.nitrotac-update.json/tests`, exe file-version check, Inno Setup installer, SHA-256 + `SHA256SUMS.txt` re-verification, and hidden smoke launch with `error.log` growth check. Fails fast with exit code 1. | Automate every mandatory release check and block release on failure. |
| `docs/qa-checklist.md` (new) | Documents the automated gate, patch test coverage, and the manual field-verification items that automation cannot claim. | Clear separation between automated and real-device verification. |
| `.github/workflows/release.yml` | Added tag/version verification and the QA gate before publication; generates patches for the last three semver tags via `make-patch.ps1 -BasePayloads`; publishes installer + all patches + `SHA256SUMS.txt`. | Prevent mismatched/unverified releases; support the last three supported base versions. |

## 3. Update and patch hardening

| File | Change | Reason |
| --- | --- | --- |
| `src/NitroTac.Core/Services/DeltaUpdateService.cs` | `PreparedPatch` records base/target version, manifest hash and per-file hashes. Added `TryValidateApplyTarget` (install dir exists, safe relative paths, reserved files rejected). Apply script now verifies each staged source hash, enforces target containment at apply time, uses a named mutex (`Local\NitroTacUpdateApply`), prevents double apply via marker + executable version, writes a marker only on success, rolls back overwritten/removed files and deletes newly added files on failure, and reports distinct exit codes (0 ok, 1 rolled back, 2 rollback failed, 3 concurrent update). | Close path-traversal/overwrite/race gaps, make apply idempotent and recoverable, and never delete files outside the patch manifest. |
| `src/NitroTac.App/Views/UpdateWindow.xaml(.cs)` | Falls back to the verified full installer with a clear status message when no patch matches or patch preparation/validation fails; uses `UseFullInstaller` consistently for labels/metadata/flow. | Safely recover from invalid/missing patches instead of leaving the user stuck. |
| `scripts/make-patch.ps1` | Preserved legacy single-base parameters; added `-BasePayloads` to generate multiple patches in one run; validates semver and base != target; skips `.pdb` and reserved update files. | Generate patches for several supported bases deterministically. |
| `tests/NitroTac.Tests/Program.cs` | Added real PowerShell apply/rollback tests in temporary directories plus a multi-base patch generation/selection test (5 new checks; 91 → 96). | Prove apply, rollback, lock handling, concurrency exclusion, path safety and multi-base selection by execution, not inspection. |

## 4. Technical debt and stability

| File | Change | Reason |
| --- | --- | --- |
| `src/NitroTac.App/Views/GuideWindow.xaml`, `GuideWindow.xaml.cs` | Deleted in 3.3.0, then restored in 3.3.1. | The deletion was a mistake: it was the active 14-topic interactive guide reachable from Health & Setup. It is restored and now opened from the dedicated **Open interactive guide (14 topics)** button, and the smoke test initializes it. |
| `src/NitroTac.Core/Services/BoostLabService.cs`, `HardwareTelemetryService.cs` | Explicitly discard unused P/Invoke results; fixed `IntPtr` construction. | Clean analyzer findings without changing behavior. |
| `src/NitroTac.App/ViewModels/AppContext.cs`, `MainWindow.xaml.cs`, `SettingsView.xaml.cs` | Centralized music toggle/volume persistence in `AppContextState.ToggleMusic` / `StepMusicVolume`. | Remove duplicated business logic shared by sidebar and settings. |
| `src/NitroTac.App/Views/SettingsView.xaml` | OBS/Discord/Chrome cards reuse `SectionTitleStyle` and `MutedLabelStyle`. | Unify repeated settings-card element styling with identical appearance. |

## Verification evidence (automated, on this machine)

- `dotnet build NITRO_TAC.slnx -c Release --nologo`: 0 warnings, 0 errors.
- Console test runner: `Total: 96 passed, 0 failed.`
- `scripts/verify-version.ps1`: passes for `3.2.0`; rejects mismatched expected version.
- `scripts/qa-release.ps1`: PASS — clean payload at version `3.2.0.0`, installer `NITRO_TAC_3.2.0_Setup.exe` built and hashed, smoke test exit code 0 with no new `error.log` entries.

## Not verified by automation (requires the user's real machine)

- Interactive installer/UAC/shortcut/uninstall flow.
- Real GitHub Releases update path (network, asset selection, patch apply, relaunch).
- GameLoop/PUBG behavior (display presets, keymap, in-game graphics/clarity, ADB, music playback through the default audio device, maximize/fullscreen, Session Guard against real Windows settings, RTL/DPI visual review).
