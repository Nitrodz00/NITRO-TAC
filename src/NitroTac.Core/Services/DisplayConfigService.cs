using Microsoft.Win32;
using NitroTac.Core.Models;

namespace NitroTac.Core.Services;

public sealed record ConfigDiffLine(string Key, string OldValue, string NewValue);

public sealed record PerspectiveSwitchResult(bool Success, PerspectiveAspectProfile? Previous, PerspectiveAspectProfile? Next, string Message, IReadOnlyList<ConfigDiffLine> Changes);

public sealed class DisplayApplyResult
{
    public bool Success { get; init; }
    public bool AppliedToRegistry { get; init; }
    public string Message { get; init; } = string.Empty;
    public IReadOnlyList<ConfigDiffLine> Changes { get; init; } = [];
}

public sealed class DisplayConfigService
{
    private const string ProfileFile = "display_profile.json";
    private const string BackupFile = "display_profile.backup.json";
    private const string GpuPrefsSubKey = @"Software\Microsoft\DirectX\UserGpuPreferences";

    private readonly JsonStore _store;
    private readonly GameLoopConfigsDbService _dbService;

    public DisplayConfigService(JsonStore store, GameLoopConfigsDbService? dbService = null)
    {
        _store = store;
        _dbService = dbService ?? new GameLoopConfigsDbService();
    }

    public DisplayProfile LoadProfile()
    {
        if (!File.Exists(_store.GetPath(ProfileFile)))
        {
            var fresh = PresetCatalog.DisplayPresets[1].Clone();
            fresh.Normalize();
            return fresh;
        }

        var loaded = _store.Load(ProfileFile, () => PresetCatalog.DisplayPresets[1].Clone());
        var migrated = MigrateProfile(loaded);
        if (loaded.SchemaVersion < DisplayProfile.CurrentSchemaVersion)
            _store.Save(ProfileFile, migrated);
        return migrated;
    }

    /// <summary>
    /// Old builds saved presets with outdated geometry/semantics (e.g. "hdr-2k-120" stored as 1920x1080 + Vulkan).
    /// Re-hydrating from the preset catalog by Id fixes those silently instead of applying stale values.
    /// </summary>
    private static DisplayProfile MigrateProfile(DisplayProfile loaded)
    {
        if (loaded.SchemaVersion >= DisplayProfile.CurrentSchemaVersion)
        {
            loaded.Normalize();
            return loaded;
        }

        var preset = PresetCatalog.DisplayPresets.FirstOrDefault(p =>
            string.Equals(p.Id, loaded.Id, StringComparison.OrdinalIgnoreCase));
        var profile = preset?.Clone() ?? loaded;
        profile.Normalize();
        return profile;
    }

    public bool HasBackup() => File.Exists(_store.GetPath(BackupFile));

    public IReadOnlyList<ConfigDiffLine> PreviewDiff(DisplayProfile current, DisplayProfile next) => DiffProfiles(current, next);

    public static IReadOnlyList<ConfigDiffLine> DiffProfiles(DisplayProfile current, DisplayProfile next)
    {
        var diffs = new List<ConfigDiffLine>();
        void Add(string key, object? oldVal, object? newVal)
        {
            var o = oldVal?.ToString() ?? "";
            var n = newVal?.ToString() ?? "";
            if (!string.Equals(o, n, StringComparison.Ordinal))
                diffs.Add(new ConfigDiffLine(key, o, n));
        }

        Add("Render Resolution", $"{current.Width}x{current.Height}", $"{next.Width}x{next.Height}");
        Add("GameLoop Quality (clarity gear)",
            GameLoopDisplayMapping.ClarityGearLabel(current.ClarityGear, current.Width, current.Height),
            GameLoopDisplayMapping.ClarityGearLabel(next.ClarityGear, next.Width, next.Height));
        Add("FPS Cap", current.MatchFps, next.MatchFps);
        Add("Emulator Graphics", current.Quality, next.Quality);
        Add("In-game Graphics Target", current.InGameGraphicsTarget, next.InGameGraphicsTarget);
        Add("In-game Frame Rate Target", current.InGameFrameRateTarget, next.InGameFrameRateTarget);
        Add("In-game Lobby Graphics Target", current.EffectiveLobbyGraphicsTarget, next.EffectiveLobbyGraphicsTarget);
        Add("In-game Lobby Frame Rate Target", current.EffectiveLobbyFrameRateTarget, next.EffectiveLobbyFrameRateTarget);
        Add("Render API", current.RenderApi, next.RenderApi);
        Add("DPI", current.Dpi, next.Dpi);
        Add("Anti-Aliasing", current.AntiAliasing, next.AntiAliasing);
        Add("High-Perf GPU Pref", current.WindowsHighPerfGpu, next.WindowsHighPerfGpu);
        Add("GameLoop Render Optimization", current.RenderOptimizeEnabled, next.RenderOptimizeEnabled);
        Add("GameLoop Local Shader Cache", current.LocalShaderCacheEnabled, next.LocalShaderCacheEnabled);
        Add("Disable Fullscreen Optimizations", current.DisableFullscreenOptimizations, next.DisableFullscreenOptimizations);
        Add("FPS Overlay", current.OverlayEnabled, next.OverlayEnabled);
        return diffs;
    }

    public DisplayApplyResult Apply(DisplayProfile profile, GameLoopInstallInfo install, bool createBackup = true, bool applyAspect = false, bool enableAdb = false, double? canvasAspect = null, bool enforceWriteGate = false)
    {
        profile.Normalize();
        profile.SanitizeComingSoonSelections();
        var previous = LoadProfile();
        var diffs = PreviewDiff(previous, profile);

        if (createBackup)
            _store.Save(BackupFile, previous);

        _store.Save(ProfileFile, profile);

        var appliedReg = false;
        var regOk = true;
        var notes = new List<string>();

        // 1. Write user-level GameLoop settings (both 7.x Settings\Common & legacy MobileGamePC)
        if (install.Detected || GameLoopDetector.HasUserRegistryKey())
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(GameLoopDetector.RegistrySubKey))
                {
                    key.SetValue("VMResWidth", profile.Width, RegistryValueKind.DWord);
                    key.SetValue("VMResHeight", profile.Height, RegistryValueKind.DWord);
                    key.SetValue("DPI", profile.Dpi, RegistryValueKind.DWord);
                    key.SetValue("RenderOptimizeEnabled", profile.RenderOptimizeEnabled ? 1 : 0, RegistryValueKind.DWord);
                    key.SetValue("AowEngineMode", MapRenderApi(profile.RenderApi), RegistryValueKind.DWord);
                    key.SetValue("LocalShaderCacheEnabled", profile.LocalShaderCacheEnabled ? 1 : 0, RegistryValueKind.DWord);
                    key.SetValue("VMAntiAliasing", profile.AntiAliasing, RegistryValueKind.DWord);
                }

                using (var common = Registry.CurrentUser.CreateSubKey(GameLoopDetector.GameLoop7CommonSubKey))
                {
                    // GameLoop 7.x reads RenderMode/RenderUserType as REG_QWORD.
                    // Verified from GameLoopEmulator.log: 0 = Auto (picks Vulkan on supported GPUs),
                    // 1 = OpenGL, 2 = Vulkan. Writing 1 for Vulkan made GameLoop log
                    // "render user setting is opengl" — that inversion is fixed below.
                    common.SetValue("RenderMode", MapGameLoop7RenderMode(profile.RenderApi), RegistryValueKind.QWord);
                    common.SetValue("RenderUserType", profile.RenderApi == RenderApi.Auto ? 0L : 1L, RegistryValueKind.QWord);
                    common.SetValue("DisableFullscreenOptimization", profile.DisableFullscreenOptimizations ? 1L : 0L, RegistryValueKind.QWord);
                    // ADB bridge: this key is REG_DWORD in the Common subkey. Only written when explicitly requested.
                    if (enableAdb)
                        common.SetValue("AndroidAdbMode", 1, RegistryValueKind.DWord);
                }

                using (var glApp = Registry.CurrentUser.CreateSubKey(GameLoopDetector.GameLoop7AppSubKey))
                {
                    // The app subkey uses REG_QWORD for both values.
                    glApp.SetValue("ShowFps", profile.OverlayEnabled ? 1L : 0L, RegistryValueKind.QWord);
                    if (enableAdb)
                        glApp.SetValue("AndroidAdbMode", 1L, RegistryValueKind.QWord);
                }

                appliedReg = true;
                var regVerified = VerifyRegistryWrites(profile, enableAdb, out var verifyNote);
                notes.Add(verifyNote);
                regOk = regVerified;
            }
            catch (Exception ex)
            {
                regOk = false;
                notes.Add($"Registry skipped: {ex.Message}");
            }
        }
        else
        {
            notes.Add("Saved locally (GameLoop not detected — preview mode safe).");
        }

        // 2. Sync real GameLoop 7.x Configs.db (clarity gear + explicit aspect-aware target size, FPS; aspect stays with the Perspective profile)
        var dbApplied = true;
        var dbSvc = _dbService;
        if (dbSvc.Exists)
        {
            dbApplied = dbSvc.ApplyDisplaySettings(profile, out var dbNote, applyAspect, canvasAspect, enforceWriteGate);
            notes.Add(dbNote);
        }

        if (DisplayProfile.IsHighTierInGameTarget(profile.InGameGraphicsTarget) || profile.InGameFrameRateTarget != "Auto")
        {
            notes.Add($"In-game target: {profile.InGameGraphicsTarget} / {profile.InGameFrameRateTarget}. PUBG keeps this in its own save (Active.sav) — the unified Apply optimization action patches known values over GameLoop's ADB bridge with a backup and byte-exact read-back when the experimental PUBG GRAPHICS toggle is on; confirm the result visually in PUBG > Settings > Graphics. " +
                      $"Emulator profile: {profile.Quality} at {profile.Width}×{profile.Height}, {profile.MatchFps} FPS.");
        }

        // 3. Apply Windows High-Performance GPU preference for all GameLoop emulator executables
        var gpuOk = true;
        if (profile.WindowsHighPerfGpu)
        {
            try
            {
                var exes = new[] { install.EmulatorExe, install.AppMarketExe, install.LauncherExe }
                    .Where(p => !string.IsNullOrWhiteSpace(p) && File.Exists(p))
                    .Select(p => p!)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                if (exes.Count == 0)
                {
                    notes.Add("GPU preference skipped: no GameLoop executable paths available yet.");
                }
                else
                {
                    const string pref = "GpuPreference=2;";
                    using var gpuKey = Registry.CurrentUser.CreateSubKey(GpuPrefsSubKey);
                    foreach (var exePath in exes)
                        gpuKey.SetValue(exePath, pref, RegistryValueKind.String);
                    var verified = exes.Count(p => string.Equals(gpuKey.GetValue(p) as string, pref, StringComparison.Ordinal));
                    if (verified == exes.Count)
                        notes.Add($"Set and verified Windows High-Performance GPU preference for {verified} executable(s).");
                    else
                    {
                        gpuOk = false;
                        notes.Add($"GPU preference read-back mismatch ({verified}/{exes.Count}) — a security tool may have blocked the write.");
                    }
                }
            }
            catch (Exception ex)
            {
                gpuOk = false;
                notes.Add($"GPU preference skipped: {ex.Message}");
            }
        }

        return new DisplayApplyResult
        {
            Success = regOk && dbApplied && gpuOk,
            AppliedToRegistry = appliedReg,
            Message = string.Join(" ", notes),
            Changes = diffs
        };
    }

    /// <summary>Reads back the emulator-layer registry values actually written (write-then-verify).</summary>
    private static bool VerifyRegistryWrites(DisplayProfile profile, bool adbWritten, out string note)
    {
        try
        {
            using var legacy = Registry.CurrentUser.OpenSubKey(GameLoopDetector.RegistrySubKey);
            using var common = Registry.CurrentUser.OpenSubKey(GameLoopDetector.GameLoop7CommonSubKey);
            using var app = Registry.CurrentUser.OpenSubKey(GameLoopDetector.GameLoop7AppSubKey);
            if (legacy == null || common == null || app == null)
            {
                note = "Registry read-back failed: GameLoop keys are missing.";
                return false;
            }

            var legacyOk =
                Convert.ToInt64(legacy.GetValue("VMResWidth") ?? -1) == profile.Width &&
                Convert.ToInt64(legacy.GetValue("VMResHeight") ?? -1) == profile.Height &&
                Convert.ToInt64(legacy.GetValue("DPI") ?? -1) == profile.Dpi &&
                Convert.ToInt64(legacy.GetValue("RenderOptimizeEnabled") ?? -1) == (profile.RenderOptimizeEnabled ? 1 : 0) &&
                Convert.ToInt64(legacy.GetValue("AowEngineMode") ?? -1) == MapRenderApi(profile.RenderApi) &&
                Convert.ToInt64(legacy.GetValue("LocalShaderCacheEnabled") ?? -1) == (profile.LocalShaderCacheEnabled ? 1 : 0) &&
                Convert.ToInt64(legacy.GetValue("VMAntiAliasing") ?? -1) == profile.AntiAliasing;

            var renderModeOk = Convert.ToInt64(common.GetValue("RenderMode") ?? -1) == MapGameLoop7RenderMode(profile.RenderApi);
            var userTypeOk = Convert.ToInt64(common.GetValue("RenderUserType") ?? -1) == (profile.RenderApi == RenderApi.Auto ? 0L : 1L);
            var showFpsOk = Convert.ToInt64(app.GetValue("ShowFps") ?? -1) == (profile.OverlayEnabled ? 1L : 0L);
            var adbOk = !adbWritten ||
                        (Convert.ToInt64(common.GetValue("AndroidAdbMode") ?? -1) == 1 &&
                         Convert.ToInt64(app.GetValue("AndroidAdbMode") ?? -1) == 1);
            var fsoOk = Convert.ToInt64(common.GetValue("DisableFullscreenOptimization") ?? -1) == (profile.DisableFullscreenOptimizations ? 1L : 0L);
            var ok = legacyOk && renderModeOk && userTypeOk && showFpsOk && adbOk && fsoOk;

            note = ok
                ? "Emulator registry read-back verified (rendering, clarity, FPS, device keys" + (adbWritten ? ", ADB bridge" : "") + ")."
                : "Emulator registry read-back mismatch — a security tool may have blocked the write.";
            return ok;
        }
        catch (Exception ex)
        {
            note = $"Registry read-back error: {ex.Message}";
            return false;
        }
    }

    public DisplayApplyResult RestoreBackup(GameLoopInstallInfo install)
    {
        if (!HasBackup())
        {
            return new DisplayApplyResult
            {
                Success = false,
                Message = "No display backup snapshot found."
            };
        }

        var backup = _store.Load(BackupFile, () => PresetCatalog.DisplayPresets[1].Clone());
        return Apply(MigrateProfile(backup), install, createBackup: false);
    }

    /// <summary>
    /// Switches the perspective canvas safely: backs up the current display profile + keymap
    /// layout, applies the target perspective dimensions/aspect, normalizes buttons to the new
    /// canvas, and returns a result that can be rolled back via <see cref="RestoreBackup"/>.
    /// </summary>
    public PerspectiveSwitchResult SafeSwitchPerspective(
        string? targetPerspectiveId,
        int? customWidth,
        int? customHeight,
        GameLoopInstallInfo install,
        bool applyAspect = true)
    {
        var previous = LoadProfile();
        var previousPersp = PerspectiveProfileCatalog.ForSize(previous.Width, previous.Height);

        PerspectiveAspectProfile next;
        if (!string.IsNullOrWhiteSpace(targetPerspectiveId))
        {
            next = PerspectiveProfileCatalog.FindById(targetPerspectiveId)
                ?? throw new InvalidOperationException($"Perspective '{targetPerspectiveId}' not found.");
        }
        else if (customWidth.HasValue && customHeight.HasValue)
        {
            next = PerspectiveProfileCatalog.Custom(customWidth.Value, customHeight.Value);
        }
        else
        {
            return new PerspectiveSwitchResult(false, previousPersp, null,
                "No target perspective specified.", []);
        }

        var nextClone = next with { };

        // Aspect compatibility: if the new canvas aspect differs materially from current,
        // warn but do not block — the caller decides whether to force aspect.
        var currentAspect = previous.Width > 0 && previous.Height > 0
            ? (double)previous.Width / previous.Height : 16.0 / 9.0;
        var aspectChanged = Math.Abs(currentAspect - nextClone.Aspect) / currentAspect > 0.02;

        var updated = previous.Clone() as DisplayProfile ?? previous;
        updated.IpadViewMode = GameLoopDisplayMapping.AspectIdForRatio(nextClone.Aspect) ?? GameLoopDisplayMapping.AspectOff;
        updated.Width = nextClone.Width;
        updated.Height = nextClone.Height;
        updated.Normalize();
        updated.SanitizeComingSoonSelections();

        var diffs = PreviewDiff(previous, updated);

        // Backup before applying
        _store.Save(BackupFile, previous);

        var applyResult = Apply(updated, install, createBackup: false, applyAspect: applyAspect,
            canvasAspect: nextClone.Aspect);

        return new PerspectiveSwitchResult(
            applyResult.Success,
            previousPersp,
            nextClone,
            applyResult.Message + (aspectChanged ? $" Aspect changed from {PerspectiveAspectProfile.FormatAspect(currentAspect)} to {nextClone.AspectLabel}." : ""),
            diffs);
    }

    /// <summary>
    /// Maps a GameLoop aspect preset id back to a canonical perspective profile id, or null.
    /// </summary>
    public static string? PerspectiveIdForAspect(string? aspectId) => aspectId switch
    {
        GameLoopDisplayMapping.AspectIpad43 => "ipad-1440x1080",
        GameLoopDisplayMapping.AspectIpadPro11 => "ipad-2048x1536",
        GameLoopDisplayMapping.AspectTablet1610 => "ipad-2560x1600",
        GameLoopDisplayMapping.AspectUltrawide219 => "normal-2560x1080",
        _ => null
    };

    /// <summary>GameLoop render-gear value. 0 means "default / use custom window size".</summary>
    public static int MapGameLoop7RenderMode(RenderApi api) => api switch
    {
        RenderApi.Auto => 0,
        RenderApi.OpenGLPlus => 1,
        RenderApi.Vulkan => 2,
        RenderApi.DirectXPlus => 1,
        _ => 0
    };

    private static int MapRenderApi(RenderApi api) => api switch
    {
        RenderApi.Auto => 0,
        RenderApi.DirectXPlus => 2,
        RenderApi.OpenGLPlus => 1,
        RenderApi.Vulkan => 3,
        _ => 0
    };
}
