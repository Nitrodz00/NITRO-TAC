using System.Diagnostics;
using System.IO;
using System.Windows.Threading;
using NitroTac.App.Services;
using NitroTac.Core.Models;
using NitroTac.Core.Services;
using NitroTac.Core.Util;

namespace NitroTac.App.ViewModels;

public sealed class AppContextState : IDisposable
{
    public JsonStore Store { get; }
    public LocalizationService L { get; }
    public GameLoopDetector Detector { get; }
    public HardwareTelemetryService Telemetry { get; }
    public DisplayConfigService DisplayConfig { get; }
    public DeviceProfileService DeviceConfig { get; }
    public WindowSelectionService WindowConfig { get; }
    public MouseAndKeymapService InputService { get; }
    public SessionGuardService SessionGuard { get; }
    public StorageBackupService StorageService { get; }
    public PcCheckService PcCheck { get; }
    public MusicPlayerService Music { get; }

    public AppSettings Settings { get; set; }
    public GameLoopInstallInfo InstallInfo { get; private set; }

    public BoundedDoubleHistory CpuHistory { get; } = new(60);
    public BoundedDoubleHistory RamHistory { get; } = new(60);
    public TelemetrySample? LatestSample { get; private set; }
    private Views.HudOverlayWindow? _hudOverlay;

    public void SetHudOverlay(bool visible, double opacityPercent = 85, double scalePercent = 100)
    {
        if (visible)
        {
            _hudOverlay ??= new Views.HudOverlayWindow();
            _hudOverlay.SetOverlayOpacity(opacityPercent);
            _hudOverlay.SetOverlayScale(scalePercent);
            _hudOverlay.Show();
        }
        else
        {
            _hudOverlay?.Hide();
        }
    }

    public event Action<TelemetrySample>? TelemetryUpdated;
    public event Action<string>? StatusMessage;
    public event Action? InstallInfoChanged;
    public event Action? PendingChanged;
    public event Action<UnifiedApplyOutcome>? OptimizationApplied;

    private readonly DispatcherTimer _timer;
    private readonly SemaphoreSlim _applyGate = new(1, 1);
    private DisplayProfile? _pendingDisplay;
    private WindowSelection? _pendingWindow;
    private DeviceProfile? _pendingDevice;
    private string? _gpuName;

    public const string PendingPubgFile = "pending_pubg_apply.json";
    public PendingPubgApply? PendingPubgApply { get; private set; }

    public AppContextState()
    {
        Store = new JsonStore();
        L = new LocalizationService();
        Detector = new GameLoopDetector();
        Telemetry = new HardwareTelemetryService();
        DisplayConfig = new DisplayConfigService(Store);
        DeviceConfig = new DeviceProfileService(Store);
        WindowConfig = new WindowSelectionService(Store);
        InputService = new MouseAndKeymapService(Store);
        SessionGuard = new SessionGuardService(Store);
        StorageService = new StorageBackupService(Store);
        PcCheck = new PcCheckService();

        Settings = Store.Load("settings.json", () => new AppSettings());
        Settings.MusicVolume = MusicSettings.ClampVolume(Settings.MusicVolume);
        Music = new MusicPlayerService(Settings.MusicPlaybackEnabled, Settings.MusicVolume);
        var queued = Store.Load(PendingPubgFile, () => new PendingPubgApply());
        PendingPubgApply = queued.IsValid() ? queued : null;
        if (!string.IsNullOrWhiteSpace(Settings.GameLoopInstallPathOverride) &&
            !GameLoopDetector.IsUsableOverride(Settings.GameLoopInstallPathOverride))
        {
            Settings.GameLoopInstallPathOverride = null;
            Store.Save("settings.json", Settings);
        }
        L.SetLanguage(Settings.Language);
        InstallInfo = Detector.Detect(Settings.GameLoopInstallPathOverride);
        GameLoopKeymapImportService.SeedBundledKeymapIfNeeded();

        // Prime CPU baseline
        Telemetry.CaptureSample();

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => TickTelemetry();
        _timer.Start();
    }

    public void RefreshInstallInfo()
    {
        if (!string.IsNullOrWhiteSpace(Settings.GameLoopInstallPathOverride) &&
            !GameLoopDetector.IsUsableOverride(Settings.GameLoopInstallPathOverride))
        {
            Settings.GameLoopInstallPathOverride = null;
        }
        InstallInfo = Detector.Detect(Settings.GameLoopInstallPathOverride);
        InstallInfoChanged?.Invoke();
    }

    public void SaveSettings()
    {
        Settings.UpdatedAt = DateTimeOffset.UtcNow;
        Store.Save("settings.json", Settings);
        L.SetLanguage(Settings.Language);
        RefreshInstallInfo();
        NotifyStatus(L.IsRtl ? "تم حفظ الإعدادات بنجاح." : "Settings saved.");
    }

    public void ToggleMusic()
    {
        Music.Toggle();
        Settings.MusicPlaybackEnabled = Music.IsEnabled;
        Store.Save("settings.json", Settings);
    }

    public void StepMusicVolume(int direction)
    {
        Music.StepVolume(direction);
        Settings.MusicVolume = Music.Volume;
        Store.Save("settings.json", Settings);
    }

    public void NotifyStatus(string text) => StatusMessage?.Invoke(text);

    /// <summary>Builds Session Guard options from saved settings. Invalid CPU specs fall back to auto.</summary>
    public (BoostOptions Options, long ParsedMask) BuildBoostOptionsFromSettings()
    {
        var s = Settings;
        var mask = SystemIntegrationService.ParseLogicalCpuSpec(s.LogicalCpusSpec, Environment.ProcessorCount);
        var opts = new BoostOptions
        {
            HighProcessPriority = true,
            ApplyCpuAffinity = true,
            AffinityMaskOverride = mask,
            SwitchToHighPerfPowerPlan = s.PreventPowerThrottling,
            UseUltimatePerformance = BoostLabService.NormalizePowerPlanMode(s.PowerPlanMode) == "ultimate",
            DisableMouseAcceleration = s.DisableMouseAccelerationInSession,
            ObsFriendlyMode = s.ObsFriendlyMode,
            PriorityLevel = s.EnginePriority,
            ReservedCoresForOs = 2
        };
        return (opts, mask);
    }

    public void StartSessionGuardFromSettings()
    {
        var (opts, mask) = BuildBoostOptionsFromSettings();
        SessionGuard.Start(opts);
        if (mask > 0)
            NotifyStatus($"Session Guard started · custom CPU mask 0x{mask:X}.");
    }

    public sealed record DisplayApplyFlowResult(
        DisplayApplyResult ApplyResult,
        bool AdbEnabled,
        string AdbNote,
        string KeymapNote,
        bool Restarted,
        string LaunchMessage,
        string CloseMessage,
        string LogCheck = "");

    /// <summary>Shared "apply graphics profile" pipeline used by Home and Boost Lab; routes through the unified Apply.</summary>
    public async Task<DisplayApplyFlowResult> ApplyDisplayProfileAsync(
        DisplayProfile profile,
        bool restartIfRunning = true,
        bool importKeymap = false)
    {
        var before = GetBaselineDisplay();
        var changes = DisplayConfig.PreviewDiff(before, profile);
        var outcome = await ApplyUnifiedOptimizationAsync(profile, GetBaselineWindow(), Settings.ApplyPubgInGameOnApply, clearPending: false);
        var applyRes = new DisplayApplyResult
        {
            Success = outcome.Success,
            AppliedToRegistry = outcome.AppliedToRegistry,
            Message = outcome.Summary,
            Changes = changes
        };
        return new DisplayApplyFlowResult(applyRes, !string.IsNullOrWhiteSpace(outcome.AdbNote), outcome.AdbNote,
            outcome.KeymapMessage, outcome.RelaunchedPubg || outcome.RestartedGameLoop, outcome.LaunchMessage,
            outcome.CloseMessage, outcome.LogCheck);
    }

    public sealed class UnifiedApplyOutcome
    {
        public bool Success { get; init; }
        public bool AppliedToRegistry { get; init; }
        public string Summary { get; init; } = string.Empty;
        public string DisplayMessage { get; init; } = string.Empty;
        public string KeymapMessage { get; init; } = string.Empty;
        public string InGameMessage { get; init; } = string.Empty;
        public string CloseMessage { get; init; } = string.Empty;
        public string LaunchMessage { get; init; } = string.Empty;
        public string LogCheck { get; init; } = string.Empty;
        public string AdbNote { get; init; } = string.Empty;
        public bool PubgInGameApplied { get; init; }
        public bool PubgInGameQueued { get; init; }
        public bool PubgInGameVerifiedAfterLaunch { get; init; }
        public bool RestartedGameLoop { get; init; }
        public bool RelaunchedPubg { get; init; }
        public bool KeymapApplied { get; init; }
        public List<string> Warnings { get; init; } = [];
        public List<string> Steps { get; init; } = [];
    }

    public string? PrimaryGpuName => _gpuName ??= GameLoopResolutionCatalog.ReadPrimaryGpuName();

    public DisplayProfile GetBaselineDisplay() => DisplayConfig.LoadProfile();

    public WindowSelection GetBaselineWindow()
    {
        var appliedId = new GameLoopKeymapProfileService(dataDir: Store.BaseDirectory).ReadAppliedProfileId();
        return WindowConfig.Load(appliedId);
    }

    public DisplayProfile GetPendingDisplay()
    {
        var pending = (_pendingDisplay ?? GetBaselineDisplay()).Clone();
        pending.Normalize();
        pending.SanitizeComingSoonSelections();
        return pending;
    }

    public WindowSelection GetPendingWindow() => (_pendingWindow ?? GetBaselineWindow()).Clone();

    public DeviceProfile GetPendingDevice() => (_pendingDevice ?? DeviceConfig.LoadProfile()).Clone();

    public bool HasPendingOptimization => _pendingDisplay != null || _pendingWindow != null || _pendingDevice != null;

    public void SetPendingOptimization(DisplayProfile display, WindowSelection window, DeviceProfile? device = null)
    {
        display.Normalize();
        display.SanitizeComingSoonSelections();
        window.Normalize();
        _pendingDisplay = display.Clone();
        _pendingWindow = window.Clone();
        if (device != null) _pendingDevice = device.Clone();
        PendingChanged?.Invoke();
    }

    public void ClearPendingOptimization()
    {
        _pendingDisplay = null;
        _pendingWindow = null;
        _pendingDevice = null;
        PendingChanged?.Invoke();
    }

    public void SetPendingPubgApply(PendingPubgApply? pending)
    {
        PendingPubgApply = pending != null && pending.IsValid() ? pending : null;
        if (PendingPubgApply != null) Store.Save(PendingPubgFile, PendingPubgApply);
        else Store.DeleteFile(PendingPubgFile);
    }

    private static (bool Ok, bool Running, string Note) ProbePubgRunning(PubgInGameGraphicsService svc)
    {
        var ok = svc.TryGetPubgRunning(out var running, out var note);
        return (ok, running, note);
    }

    private static async Task<bool> WaitForPubgReadyAsync(PubgInGameGraphicsService svc, int timeoutMs = 90000)
    {
        var deadline = Environment.TickCount64 + timeoutMs;
        while (Environment.TickCount64 < deadline)
        {
            var probe = await Task.Run(() => ProbePubgRunning(svc));
            if (probe.Ok && probe.Running) return true;
            await Task.Delay(3000);
        }
        return false;
    }

    /// <summary>
    /// Unified Apply optimization pipeline:
    /// if GameLoop is running → (1) fully close GameLoop processes and service first, (2) write registry +
    /// Configs.db + Window keymap/aspect with read-back, (3) relaunch GameLoop/PUBG, wait for the ADB bridge,
    /// then (when PUBG GRAPHICS has concrete Match quality + frame rate and the toggle is on) stop PUBG, back up,
    /// patch Active.sav, sync + byte read-back, relaunch PUBG and re-read to verify persistence.
    /// If GameLoop is closed → write everything directly and queue any ADB patch for the Launch button.
    /// </summary>
    public async Task<UnifiedApplyOutcome> ApplyUnifiedOptimizationAsync(
        DisplayProfile profile,
        WindowSelection windowSelection,
        bool applyPubgInGame,
        Action<string>? progress = null,
        bool clearPending = true,
        DeviceProfile? deviceProfile = null)
    {
        // Only one apply/launch pipeline may touch GameLoop, registry, ADB or Active.sav at a time.
        if (!await _applyGate.WaitAsync(0))
            return BusyOutcome();
        try
        {
            return await ApplyUnifiedOptimizationCoreAsync(profile, windowSelection, applyPubgInGame, progress, clearPending, deviceProfile);
        }
        finally
        {
            _applyGate.Release();
        }
    }

    private UnifiedApplyOutcome BusyOutcome() => new()
    {
        Success = false,
        Summary = L.IsRtl
            ? "عملية تطبيق أخرى قيد التشغيل بالفعل. انتظر انتهاءها ثم أعد المحاولة."
            : "Another apply operation is already running. Wait for it to finish, then try again.",
        Warnings = [L.IsRtl ? "تم تجاهل الطلب المكرر." : "Duplicate request ignored."]
    };

    private async Task<UnifiedApplyOutcome> ApplyUnifiedOptimizationCoreAsync(
        DisplayProfile profile,
        WindowSelection windowSelection,
        bool applyPubgInGame,
        Action<string>? progress = null,
        bool clearPending = true,
        DeviceProfile? deviceProfile = null)
    {
        profile.Normalize();
        windowSelection.Normalize();
        var rtl = L.IsRtl;
        string Say(string en, string ar) => rtl ? ar : en;
        var steps = new List<string>();
        void Step(string en, string ar)
        {
            var msg = Say(en, ar);
            steps.Add(msg);
            progress?.Invoke(msg);
        }

        var baselineDevice = DeviceConfig.LoadProfile();
        var device = (deviceProfile ?? baselineDevice).Clone();
        device.CpuCores = Math.Clamp(device.CpuCores, 1, Math.Max(1, Environment.ProcessorCount));
        device.RamMb = Math.Clamp(device.RamMb, 1024, 32768);
        var resolvedWindow = WindowSelectionService.Resolve(windowSelection, device);
        var (monitorWidth, monitorHeight, _) = SystemIntegrationService.GetMonitorDisplayMode();
        var warnings = UnifiedOptimizationPlanner
            .BuildWarnings(profile, windowSelection, device, profile.RenderApi, PrimaryGpuName, applyPubgInGame, Settings.IncludeKeymapOnApply, monitorWidth, monitorHeight)
            .ToList();
        var allocationCheck = DeviceConfig.ValidateAgainstHost(device, Environment.ProcessorCount, HardwareTelemetryService.ReadMemory().Item2);
        warnings.AddRange(allocationCheck.Warnings);

        UnifiedApplyOutcome Outcome(
            bool success, string? summary = null, DisplayApplyResult? displayResult = null,
            string keymapMessage = "", string inGameMessage = "", string closeMessage = "",
            string launchMessage = "", string logCheck = "", string adbNote = "",
            bool pubgApplied = false, bool pubgQueued = false, bool pubgVerified = false,
            bool restartedGameLoop = false, bool relaunchedPubg = false, bool keymapApplied = false)
        {
            var lines = new List<string>();
            lines.Add(success
                ? Say("Applied successfully.", "تم التطبيق بنجاح.")
                : Say("Apply finished with problems.", "اكتمل التطبيق مع وجود مشاكل."));
            if (steps.Count > 0)
            {
                lines.Add(string.Empty);
                lines.Add(Say("Steps:", "الخطوات:"));
                lines.AddRange(steps.Select(s => "• " + s));
            }
            if (warnings.Count > 0)
            {
                lines.Add(string.Empty);
                lines.Add(Say("Warnings:", "تحذيرات:"));
                lines.AddRange(warnings.Select(w => "! " + w));
            }
            if (success)
            {
                lines.Add(string.Empty);
                lines.Add(Say(
                    "Confirm the result visually in PUBG > Settings > Graphics. Emulator logs are never treated as proof of HDR or 120 FPS.",
                    "أكد النتيجة بصرياً داخل PUBG > Settings > Graphics. سجلات المحاكي لا تُعتبر أبداً دليلاً على تفعيل HDR أو 120 FPS."));
            }
            return new UnifiedApplyOutcome
            {
                Success = success,
                AppliedToRegistry = displayResult?.AppliedToRegistry ?? false,
                Summary = summary ?? string.Join(Environment.NewLine, lines),
                DisplayMessage = displayResult?.Message ?? string.Empty,
                KeymapMessage = keymapMessage,
                InGameMessage = inGameMessage,
                CloseMessage = closeMessage,
                LaunchMessage = launchMessage,
                LogCheck = logCheck,
                AdbNote = adbNote,
                PubgInGameApplied = pubgApplied,
                PubgInGameQueued = pubgQueued,
                PubgInGameVerifiedAfterLaunch = pubgVerified,
                RestartedGameLoop = restartedGameLoop,
                RelaunchedPubg = relaunchedPubg,
                KeymapApplied = keymapApplied,
                Warnings = warnings,
                Steps = steps
            };
        }

        SetPendingPubgApply(null);
        var pubgReq = applyPubgInGame ? UnifiedOptimizationPlanner.BuildPubgRequest(profile) : null;
        var (glRunning, _) = HardwareTelemetryService.ReadGameLoopProcesses();
        var wasRunning = glRunning > 0;
        var pubgWasRunning = false;
        var closedForApply = false;
        var pubgApplied = false;
        var pubgVerified = false;
        var pubgQueued = false;
        var keymapApplied = false;
        var restartedGameLoop = false;
        var relaunchedPubg = false;
        var keymapOk = true;
        var pubgOk = true;
        var keymapMessage = string.Empty;
        var inGameMessage = string.Empty;
        var closeMessage = string.Empty;
        var launchMessage = string.Empty;
        var logCheck = string.Empty;
        var adbNote = string.Empty;
        DisplayApplyResult? displayRes = null;

        try
        {
            if (wasRunning)
            {
                var probeSvc = new PubgInGameGraphicsService(Store, InstallInfo);
                var probe = await Task.Run(() => ProbePubgRunning(probeSvc));
                pubgWasRunning = probe.Ok && probe.Running;
                if (pubgReq != null && !probe.Ok)
                    Step("ADB bridge not checked before close: " + probe.Note,
                        "لم يتم التحقق من جسر ADB قبل الإغلاق: " + probe.Note);
                if (pubgReq != null)
                    Step("Closing GameLoop completely before patching Active.sav (the save is patched only after restart + sync)...",
                        "إغلاق GameLoop بالكامل قبل تعديل Active.sav (يُعدَّل الملف فقط بعد إعادة التشغيل والمزامنة)...");
                else
                    Step("Closing GameLoop completely (processes + service)...",
                        "إغلاق GameLoop بالكامل (العمليات + الخدمة)...");

                // Ask the guest to stop PUBG and flush its filesystem before the emulator is
                // terminated, so cached save writes are not lost when the process is killed.
                var flushNote = await Task.Run(() => probeSvc.FlushGuestBeforeClose());
                if (pubgReq != null || !flushNote.StartsWith("Guest flush before close skipped", StringComparison.Ordinal))
                    Step(flushNote, flushNote);

                var closeRes = await Task.Run(() => SystemIntegrationService.CloseGameLoopAll());
                closeMessage = closeRes.Message;
                if (closeRes.RemainingProcesses.Count > 0)
                {
                    var msg = Say(
                        "GameLoop is still running — settings were NOT written. Approve the administrator (UAC) prompt, then try again.",
                        "ما زال GameLoop يعمل — لم تُكتب الإعدادات. وافق على نافذة صلاحيات المسؤول (UAC) ثم أعد المحاولة.");
                    warnings.Add(msg);
                    Step(closeMessage, closeMessage);
                    return Outcome(false, msg, inGameMessage: inGameMessage, closeMessage: closeMessage);
                }
                closedForApply = true;
                Step(closeMessage, closeMessage);
                await Task.Delay(900);
            }

            Step("Writing emulator settings to Windows registry and Configs.db...",
                "كتابة إعدادات المحاكي إلى الريجستري وConfigs.db...");
            displayRes = await Task.Run(() => DisplayConfig.Apply(profile, InstallInfo, Settings.AutoBackupBeforeApply, applyAspect: false, enableAdb: true, canvasAspect: resolvedWindow.Profile.Aspect, enforceWriteGate: true));
            Step(displayRes.Success ? "Emulator settings written and verified." : "Emulator settings reported a problem (see result below).",
                displayRes.Success ? "تمت كتابة إعدادات المحاكي والتحقق منها." : "أبلغت إعدادات المحاكي عن مشكلة (انظر النتيجة أدناه).");
            if (!displayRes.Success) warnings.Add(displayRes.Message);

            var deviceOk = true;
            var deviceChanged =
                !string.Equals(device.Manufacturer, baselineDevice.Manufacturer, StringComparison.Ordinal) ||
                !string.Equals(device.Model, baselineDevice.Model, StringComparison.Ordinal) ||
                !string.Equals(device.Board, baselineDevice.Board, StringComparison.Ordinal) ||
                device.CpuCores != baselineDevice.CpuCores || device.RamMb != baselineDevice.RamMb;
            if (deviceChanged)
            {
                Step($"Applying device profile: {device.Name} ({device.CpuCores} cores · {device.RamMb} MB)...",
                    $"تطبيق ملف الجهاز: {device.Name} ({device.CpuCores} أنوية · {device.RamMb} MB)...");
                var devMsg = await Task.Run(() => DeviceConfig.Apply(device, InstallInfo));
                Step(devMsg, devMsg);
                if (devMsg.Contains("failed", StringComparison.OrdinalIgnoreCase) ||
                    devMsg.Contains("skipped", StringComparison.OrdinalIgnoreCase))
                {
                    deviceOk = false;
                    warnings.Add(devMsg);
                }
            }

            if (Settings.ApplySessionSettingsOnOptimize)
            {
                StartSessionGuardFromSettings();
                Step("Session tuning applied from Boost Lab (priority, affinity, power plan) and kept reversible by Session Guard.",
                    "تم تطبيق ضبط الجلسة من Boost Lab (الأولوية، الأنوية، خطة الطاقة) مع إمكانية استعادته عبر حارس الجلسة.");
            }

            var adb = await Task.Run(() => GameLoopAdbService.EnsureAdbEnabled());
            adbNote = adb.Note;

            var profileSvc = new GameLoopKeymapProfileService(dataDir: Store.BaseDirectory);
            if (Settings.IncludeKeymapOnApply)
            {
                Step($"Applying Window keymap: {resolvedWindow.Profile.Name} ({resolvedWindow.Profile.Dimensions}, {resolvedWindow.Profile.AspectLabel})...",
                    $"تطبيق مخطط Window: {resolvedWindow.Profile.Name} ({resolvedWindow.Profile.Dimensions}, {resolvedWindow.Profile.AspectLabel})...");
                var layout = InputService.LoadProfileKeymap(resolvedWindow.Profile);
                InputService.SaveProfileKeymap(resolvedWindow.Profile, layout);
                var keymapRes = await Task.Run(() => profileSvc.Apply(resolvedWindow.Profile, layout, enforceWriteGate: true));
                keymapMessage = keymapRes.Message;
                if (keymapRes.Success)
                {
                    InputService.ApplyProfileKeymap(layout);
                    keymapApplied = true;
                    Step(keymapRes.Message, keymapRes.Message);
                }
                else
                {
                    keymapOk = false;
                    warnings.Add(keymapRes.Message);
                    Step(keymapRes.Message, keymapRes.Message);
                }
            }
            else
            {
                keymapMessage = Say(
                    "Window keymap skipped: auto-apply is off in Mouse & Keys.",
                    "تم تخطي مخطط Window: التطبيق التلقائي معطّل في Mouse & Keys.");
                Step(keymapMessage, keymapMessage);
            }

            WindowConfig.Save(resolvedWindow.Selection);

            if (!wasRunning && pubgReq != null)
            {
                SetPendingPubgApply(PendingPubgApply.From(pubgReq));
                pubgQueued = true;
                inGameMessage = Say(
                    $"PUBG GRAPHICS queued: {UnifiedOptimizationPlanner.DescribePubgRequest(profile)}. Press Launch PUBG Mobile to apply it over ADB (backup → patch → sync → read-back → relaunch → re-read).",
                    $"تم جدولة PUBG GRAPHICS: {UnifiedOptimizationPlanner.DescribePubgRequest(profile)}. اضغط Launch PUBG Mobile لتطبيقه عبر ADB (نسخة احتياطية → تعديل → مزامنة → قراءة تحقق → إعادة تشغيل → قراءة مجدداً).");
                Step(inGameMessage, inGameMessage);
            }

            if (closedForApply)
            {
                await Task.Delay(500);
                var logPath = GameLoopLogVerifier.FindLogFile(InstallInfo);
                var logOffset = GameLoopLogVerifier.CaptureOffset(logPath);

                if (pubgReq != null)
                {
                    relaunchedPubg = TryLaunchGame(PresetCatalog.GameTargets[0], out launchMessage);
                    Step(relaunchedPubg ? "GameLoop was closed and PUBG Mobile relaunched to apply in-game settings."
                                        : "Could not relaunch PUBG: " + launchMessage,
                        relaunchedPubg ? "تم إغلاق GameLoop وإعادة تشغيل PUBG Mobile لتطبيق الإعدادات الداخلية."
                                       : "تعذرت إعادة تشغيل PUBG: " + launchMessage);
                    if (relaunchedPubg)
                    {
                        Step("Waiting for the GameLoop ADB bridge and PUBG Mobile to start...",
                            "انتظار جسر ADB وبدء PUBG Mobile...");
                        var applySvc = new PubgInGameGraphicsService(Store, InstallInfo);
                        var ready = await WaitForPubgReadyAsync(applySvc, 90000);
                        if (!ready)
                        {
                            pubgOk = false;
                            var msg = Say(
                                "PUBG/ADB did not become ready within 90 s; in-game settings were NOT patched. Close GameLoop fully and press Apply optimization again.",
                                "PUBG/ADB لم يصبح جاهزاً خلال 90 ثانية؛ لم تُعدَّل الإعدادات الداخلية. أغلق GameLoop بالكامل واضغط Apply optimization مرة أخرى.");
                            warnings.Add(msg);
                            inGameMessage = msg;
                            Step(msg, msg);
                        }
                        else
                        {
                            await Task.Delay(2000);
                            Step("Patching PUBG in-game settings: stop PUBG → backup → patch → sync → read-back → relaunch → re-read...",
                                "تعديل إعدادات PUBG الداخلية: إيقاف PUBG → نسخة احتياطية → تعديل → مزامنة → قراءة تحقق → إعادة تشغيل → قراءة مجدداً...");
                            var applyReq = pubgReq with { LaunchAfter = true, WaitForGameAfterLaunch = true };
                            var inGameRes = await Task.Run(() => applySvc.Apply(applyReq, progress));
                            if (!inGameRes.Success)
                            {
                                pubgOk = false;
                                inGameMessage = "PUBG GRAPHICS patch failed: " + inGameRes.Summary;
                                warnings.Add(inGameMessage);
                                Step(inGameMessage, inGameMessage);
                            }
                            else
                            {
                                pubgApplied = inGameRes.Changed;
                                inGameMessage = inGameRes.Summary;
                                pubgVerified = inGameRes.VerifiedAfterLaunch;
                                Step("Active.sav treated over ADB: " + inGameRes.Summary,
                                    "تمت معالجة Active.sav عبر ADB: " + inGameRes.Summary);
                                if (!pubgVerified)
                                {
                                    pubgOk = false;
                                    var msg = Say(
                                        "PUBG GRAPHICS was written, but post-launch read-back did NOT confirm the values persisted — treat as NOT applied until Read from PUBG confirms. Confirm visually in PUBG > Settings > Graphics.",
                                        "كُتبت قيم PUBG GRAPHICS، لكن القراءة بعد التشغيل لم تؤكد بقاءها — اعتبرها غير مطبقة حتى يؤكد Read from PUBG ذلك. أكد بصرياً داخل PUBG > Settings > Graphics.");
                                    warnings.Add(msg);
                                    inGameMessage += " " + msg;
                                    Step(msg, msg);
                                }
                            }
                        }
                        logCheck = await GameLoopLogVerifier.VerifyAsync(InstallInfo, profile, logOffset, rtl, canvasAspect: resolvedWindow.Profile.Aspect);
                    }
                    else
                    {
                        pubgOk = false;
                        warnings.Add(Say("GameLoop/PUBG relaunch failed: " + launchMessage,
                            "فشلت إعادة تشغيل GameLoop/PUBG: " + launchMessage));
                    }
                }
                else if (pubgWasRunning)
                {
                    relaunchedPubg = TryLaunchGame(PresetCatalog.GameTargets[0], out launchMessage);
                    Step(relaunchedPubg ? "GameLoop was closed and PUBG Mobile relaunched automatically."
                                        : "Could not relaunch PUBG: " + launchMessage,
                        relaunchedPubg ? "تم إغلاق GameLoop وإعادة تشغيل PUBG Mobile تلقائياً."
                                       : "تعذرت إعادة تشغيل PUBG: " + launchMessage);
                    if (relaunchedPubg)
                        logCheck = await GameLoopLogVerifier.VerifyAsync(InstallInfo, profile, logOffset, rtl, canvasAspect: resolvedWindow.Profile.Aspect);
                }
                else
                {
                    restartedGameLoop = TryLaunchGameLoop(out launchMessage);
                    Step(restartedGameLoop ? "GameLoop restarted automatically." : "Could not restart GameLoop: " + launchMessage,
                        restartedGameLoop ? "تمت إعادة تشغيل GameLoop تلقائياً." : "تعذرت إعادة تشغيل GameLoop: " + launchMessage);
                    if (restartedGameLoop)
                        logCheck = await GameLoopLogVerifier.VerifyAsync(InstallInfo, profile, logOffset, rtl, canvasAspect: resolvedWindow.Profile.Aspect);
                }
            }

            var launchOk = !closedForApply || (pubgReq != null ? relaunchedPubg : pubgWasRunning ? relaunchedPubg : restartedGameLoop);
            var success = displayRes.Success && deviceOk && keymapOk && pubgOk && launchOk;
            if (!success && !launchOk && closedForApply)
                warnings.Add(Say("GameLoop/PUBG relaunch failed: " + launchMessage, "فشلت إعادة تشغيل GameLoop/PUBG: " + launchMessage));

            if (clearPending && success)
            {
                _pendingDisplay = null;
                _pendingWindow = null;
                _pendingDevice = null;
                PendingChanged?.Invoke();
            }
            var outcome = Outcome(success, displayResult: displayRes, keymapMessage: keymapMessage,
                inGameMessage: inGameMessage, closeMessage: closeMessage, launchMessage: launchMessage,
                logCheck: logCheck, adbNote: adbNote, pubgApplied: pubgApplied, pubgQueued: pubgQueued,
                pubgVerified: pubgVerified, restartedGameLoop: restartedGameLoop,
                relaunchedPubg: relaunchedPubg, keymapApplied: keymapApplied);
            OptimizationApplied?.Invoke(outcome);
            return outcome;
        }
        catch (Exception ex)
        {
            warnings.Add(ex.Message);
            Step("Apply error: " + ex.Message, "خطأ أثناء التطبيق: " + ex.Message);
            return Outcome(false, inGameMessage: inGameMessage, displayResult: displayRes);
        }
    }

    /// <summary>Bottom-bar Launch PUBG Mobile: launches the game and applies any queued ADB in-game patch.</summary>
    public async Task<UnifiedApplyOutcome> LaunchPubgAndApplyPendingAsync(GameLaunchTarget target, Action<string>? progress = null)
    {
        if (!await _applyGate.WaitAsync(0))
            return BusyOutcome();
        try
        {
            return await LaunchPubgAndApplyPendingCoreAsync(target, progress);
        }
        finally
        {
            _applyGate.Release();
        }
    }

    private async Task<UnifiedApplyOutcome> LaunchPubgAndApplyPendingCoreAsync(GameLaunchTarget target, Action<string>? progress = null)
    {
        var rtl = L.IsRtl;
        string Say(string en, string ar) => rtl ? ar : en;
        var steps = new List<string>();
        void Step(string en, string ar)
        {
            var msg = Say(en, ar);
            steps.Add(msg);
            progress?.Invoke(msg);
        }
        var warnings = new List<string>();
        var pending = PendingPubgApply;

        UnifiedApplyOutcome Finish(bool success, string summary, string launchMessage = "", string inGameMessage = "",
            bool pubgApplied = false, bool pubgQueued = false, bool pubgVerified = false)
        {
            var lines = new List<string> { summary };
            if (steps.Count > 0)
            {
                lines.Add(string.Empty);
                lines.Add(Say("Steps:", "الخطوات:"));
                lines.AddRange(steps.Select(s => "• " + s));
            }
            if (warnings.Count > 0)
            {
                lines.Add(string.Empty);
                lines.Add(Say("Warnings:", "تحذيرات:"));
                lines.AddRange(warnings.Select(w => "! " + w));
            }
            return new UnifiedApplyOutcome
            {
                Success = success,
                Summary = string.Join(Environment.NewLine, lines),
                LaunchMessage = launchMessage,
                InGameMessage = inGameMessage,
                PubgInGameApplied = pubgApplied,
                PubgInGameQueued = pubgQueued,
                PubgInGameVerifiedAfterLaunch = pubgVerified,
                RelaunchedPubg = pending != null && success,
                Warnings = warnings,
                Steps = steps
            };
        }

        var launched = TryLaunchGame(target, out var launchMsg);
        Step(launchMsg, launchMsg);
        if (pending == null)
        {
            return Finish(launched,
                launched ? Say($"Launched {target.DisplayName}.", $"تم تشغيل {target.DisplayName}.")
                         : Say($"Could not launch {target.DisplayName}: {launchMsg}", $"تعذر تشغيل {target.DisplayName}: {launchMsg}"),
                launchMessage: launchMsg);
        }
        if (!launched)
        {
            warnings.Add(Say("PUBG GRAPHICS is still queued; press Launch PUBG Mobile again.",
                "إعدادات PUBG GRAPHICS ما زالت مجدولة؛ اضغط Launch PUBG Mobile مرة أخرى."));
            return Finish(false, Say($"Could not launch {target.DisplayName}: {launchMsg}", $"تعذر تشغيل {target.DisplayName}: {launchMsg}"),
                launchMessage: launchMsg, inGameMessage: pending.Describe(), pubgQueued: true);
        }

        try
        {
            Step("Waiting for the GameLoop ADB bridge and PUBG Mobile to start...",
                "انتظار جسر ADB وبدء PUBG Mobile...");
            var svc = new PubgInGameGraphicsService(Store, InstallInfo);
            var ready = await WaitForPubgReadyAsync(svc, 90000);
            if (!ready)
            {
                warnings.Add(Say("PUBG/ADB did not become ready within 90 s; the in-game apply stays queued.",
                    "PUBG/ADB لم يصبح جاهزاً خلال 90 ثانية؛ سيبقى التطبيق الداخلي مجدولاً."));
                return Finish(false, Say("PUBG launched, but in-game settings are still queued (ADB bridge not ready).",
                    "تم تشغيل PUBG، لكن الإعدادات الداخلية ما زالت مجدولة (جسر ADB غير جاهز)."),
                    launchMessage: launchMsg, inGameMessage: pending.Describe(), pubgQueued: true);
            }

            await Task.Delay(2000);
            Step($"Applying queued PUBG GRAPHICS over ADB: {pending.Describe()}...",
                $"تطبيق PUBG GRAPHICS المجدولة عبر ADB: {pending.Describe()}...");
            var res = await Task.Run(() => svc.Apply(pending.ToRequest(launchAfter: true, waitForGameAfterLaunch: true), progress));
            if (!res.Success)
            {
                warnings.Add(res.Summary);
                return Finish(false, Say("Queued PUBG GRAPHICS apply failed: " + res.Summary,
                    "فشل تطبيق PUBG GRAPHICS المجدولة: " + res.Summary),
                    launchMessage: launchMsg, inGameMessage: res.Summary, pubgQueued: true);
            }
            if (!res.VerifiedAfterLaunch)
            {
                var msg = Say(
                    "PUBG GRAPHICS was written, but post-launch read-back did NOT confirm the values persisted — treat as NOT applied until Read from PUBG confirms. Confirm visually in PUBG > Settings > Graphics.",
                    "كُتبت قيم PUBG GRAPHICS، لكن القراءة بعد التشغيل لم تؤكد بقاءها — اعتبرها غير مطبقة حتى يؤكد Read from PUBG ذلك. أكد بصرياً داخل PUBG > Settings > Graphics.");
                warnings.Add(msg);
                return Finish(false, Say("Queued PUBG GRAPHICS was not confirmed after launch. ", "لم يتم تأكيد PUBG GRAPHICS المجدولة بعد التشغيل. ") + res.Summary,
                    launchMessage: launchMsg, inGameMessage: res.Summary + " " + msg, pubgApplied: res.Changed, pubgVerified: false);
            }

            SetPendingPubgApply(null);
            Step(res.Summary, res.Summary);
            return Finish(true,
                Say("PUBG launched and queued in-game settings applied and verified after relaunch. ", "تم تشغيل PUBG وتطبيق الإعدادات الداخلية المجدولة والتحقق منها بعد إعادة التشغيل. ") + res.Summary,
                launchMessage: launchMsg, inGameMessage: res.Summary, pubgApplied: res.Changed, pubgVerified: true);
        }
        catch (Exception ex)
        {
            warnings.Add(ex.Message);
            return Finish(false, Say("Queued PUBG GRAPHICS apply failed: " + ex.Message,
                "فشل تطبيق PUBG GRAPHICS المجدولة: " + ex.Message),
                launchMessage: launchMsg, inGameMessage: pending.Describe(), pubgQueued: true);
        }
    }

    public bool TryLaunchGameLoop(out string message)
    {
        if (!InstallInfo.Detected)
        {
            message = L.IsRtl
                ? "لم يتم العثور على GameLoop لإعادة تشغيله. حدد مساره من الإعدادات."
                : "GameLoop is not detected to restart it. Set its folder in Settings.";
            return false;
        }

        var exe = new[] { InstallInfo.AppMarketExe, InstallInfo.LauncherExe, InstallInfo.EmulatorExe }
            .FirstOrDefault(p => !string.IsNullOrWhiteSpace(p) && File.Exists(p));
        if (exe == null)
        {
            message = "GameLoop executable was not found in the configured folder.";
            return false;
        }

        try
        {
            Process.Start(new ProcessStartInfo(exe)
            {
                UseShellExecute = true,
                WorkingDirectory = Path.GetDirectoryName(exe) ?? string.Empty
            });
            message = L.IsRtl ? "تمت إعادة تشغيل GameLoop." : "GameLoop restarted.";
            return true;
        }
        catch (Exception ex)
        {
            message = "Could not restart GameLoop: " + ex.Message;
            return false;
        }
    }

    public bool TryLaunchGame(GameLaunchTarget target, out string message)
    {
        if (!InstallInfo.Detected)
        {
            message = L.IsRtl
                ? $"لم يتم العثور على GameLoop لتشغيل {target.DisplayName}. يمكنك تحديد المسار يدوياً من الإعدادات."
                : $"GameLoop is not detected to launch {target.DisplayName}. Set its folder in Settings.";
            return false;
        }

        // Prefer GameLoopLauncher.exe with direct game launch args (bypasses GameLoop Market UI!)
        if (!string.IsNullOrWhiteSpace(InstallInfo.LauncherExe) && File.Exists(InstallInfo.LauncherExe))
        {
            try
            {
                var args = GameLoopDetector.DirectLaunchArgsFor(target, InstallInfo);
                Process.Start(new ProcessStartInfo(InstallInfo.LauncherExe, args)
                {
                    UseShellExecute = true,
                    WorkingDirectory = Path.GetDirectoryName(InstallInfo.LauncherExe) ?? string.Empty
                });
                message = L.IsRtl
                    ? $"تم تشغيل {target.DisplayName} مباشرة."
                    : $"Launched {target.DisplayName} directly.";
                return true;
            }
            catch (Exception ex)
            {
                message = $"Could not launch: {ex.Message}";
                return false;
            }
        }

        var exe = InstallInfo.AppMarketExe ?? InstallInfo.EmulatorExe;
        if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe))
        {
            message = "GameLoop executable was not found in the configured folder.";
            return false;
        }

        try
        {
            var args = exe.EndsWith("AppMarket.exe", StringComparison.OrdinalIgnoreCase)
                ? $"-startpkg {target.PackageName}"
                : string.Empty;
            Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true });
            message = $"Launched {target.DisplayName}.";
            return true;
        }
        catch (Exception ex)
        {
            message = $"Could not launch: {ex.Message}";
            return false;
        }
    }

    private int _telemetryBusy;

    private void TickTelemetry()
    {
        if (Interlocked.Exchange(ref _telemetryBusy, 1) == 1) return;
        Task.Run(() =>
        {
            try
            {
                var sample = Telemetry.CaptureSample();
                var dispatcher = System.Windows.Application.Current?.Dispatcher;
                if (dispatcher == null) return;
                dispatcher.BeginInvoke(() =>
                {
                    LatestSample = sample;
                    CpuHistory.Add(sample.CpuPercent);
                    RamHistory.Add(sample.RamUsedPercent);
                    TelemetryUpdated?.Invoke(sample);
                });
            }
            catch { }
            finally
            {
                Interlocked.Exchange(ref _telemetryBusy, 0);
            }
        });
    }

    public void Dispose()
    {
        _timer.Stop();
        _hudOverlay?.Close();
        Music.Dispose();
        SessionGuard.Dispose();
        Telemetry.Dispose();
    }
}
