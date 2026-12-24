# NITRO TAC QA Release Gate

This checklist is enforced by [`scripts/qa-release.ps1`](../scripts/qa-release.ps1). Any mandatory failure stops the gate with a non-zero exit code and blocks release publication.

## Automated gate (mandatory)

| # | Check | Evidence / pass condition |
|---|-------|---------------------------|
| 1 | Single version source | `Directory.Build.props` is the only version definition (`scripts/get-version.ps1`). |
| 2 | Version consistency | App/Core/Tests projects do not override `<Version>`; installer `.iss` has no hardcoded fallback; release workflow reads `Directory.Build.props`; README heading, badge and download link match the version; `docs/release-notes/v<version>.md` exists (`scripts/verify-version.ps1`). |
| 3 | Release build | `dotnet build NITRO_TAC.slnx -c Release --nologo` succeeds with **0 errors and 0 warnings**. |
| 4 | Automated tests | `tests/NitroTac.Tests` console runner reports `0 failed` and at least one passed test. Includes update/patch apply, rollback, locked file, path safety, double-apply, mutex/concurrency and multi-base patch tests. |
| 5 | Payload publish | Self-contained `win-x64` publish succeeds and contains `NitroTac.exe`, `NitroTac.dll`, app icon, bundled keymap and bundled MP3. |
| 6 | Payload cleanliness | No `.pdb`, `.tmp`, `.part`, `.log`, `.cs`, `patch-manifest.json`, `.nitrotac-update.json` or test assemblies in the published payload. |
| 7 | Payload version | Published `NitroTac.exe` file version matches `Directory.Build.props`. |
| 8 | Installer build | Inno Setup compiles `installer/NITRO_TAC.iss` with `/D` defines from the single version source and produces `dist/NITRO_TAC_<version>_Setup.exe`. |
| 9 | File integrity | `dist/SHA256SUMS.txt` is generated and every listed installer/patch hash is re-computed and matched. |
| 10 | Smoke test | Published `NitroTac.exe --smoke-test` (using `RunAsInvoker` compatibility so UAC is not triggered) starts, constructs the main window/tray, stays alive, closes with exit code 0, and does not append to `%APPDATA%\NITRO_TAC\error.log`. |

Run the gate from the repository root:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/qa-release.ps1
```

Optional development switches: `-SkipInstaller`, `-SkipSmoke`. They print a visible `[QA SKIP]` line and must not be used for a release.

## Incremental patch coverage

- `TryPreparePatch` rejects archives without a manifest, wrong format, wrong base/target version, unsafe paths (`..`, absolute, drive-qualified), duplicate entries, reserved files, size/hash mismatches, undeclared files and empty patches.
- Real PowerShell apply-script tests cover: successful apply with changed/added/removed files and marker; missing source file, modified/wrong target file and locked target file; mid-operation failure followed by rollback; rollback restoring removed files and deleting newly added files; double-apply prevention via marker and executable version; unsafe target path rejection; mutex exclusion for concurrent updates; user files outside the manifest preserved byte-for-byte.
- `scripts/make-patch.ps1 -BasePayloads` generates patches for multiple base versions in one run; release workflow prepares the **last three semver tags** and publishes every matching patch plus its SHA-256.
- The app selects the patch whose `baseVersion` exactly equals its installed version; if no patch matches or validation fails, the update window falls back to the verified full installer with a clear message.

## Manual / field verification (not replaced by automation)

These require the user's real Windows desktop and GameLoop/PUBG environment and are intentionally **not** claimed by automated tests:

- Interactive installation/upgrade from `dist/NITRO_TAC_<version>_Setup.exe` (UAC, shortcuts, uninstaller).
- Real update path from the previous public release through GitHub Releases (network, release asset selection, UAC, patch apply/relaunch).
- GameLoop/PUBG effects: display presets, keymap application, in-game graphics/clarity, ADB paths, music playback through default audio device, maximize/fullscreen across monitor configurations.
- Session Guard against real Windows power/mouse settings and crash/restart recovery.
- Arabic/English RTL layout visual review at different DPI scales.

Do not push a tag or publish a release until the user has verified the candidate build on their own machine.
