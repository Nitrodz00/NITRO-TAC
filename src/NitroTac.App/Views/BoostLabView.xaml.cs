using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using NitroTac.Core.Models;
using NitroTac.Core.Services;

namespace NitroTac.App.Views;

public partial class BoostLabView : UserControl
{
    private CacheScanResult? _lastScan;
    private bool _guardEventsHooked;

    public BoostLabView()
    {
        InitializeComponent();
        var state = App.State;
        var L = state.L;
        TitleText.Text = L["Boost.Title"];
        DescText.Text = L["Boost.Desc"];
        LowDelayTitle.Text = L["Boost.LowDelayTitle"];
        LowDelayDesc.Text = L["Boost.LowDelayDesc"];
        LowDelayBtn.Content = L["Boost.LowDelayBtn"];
        CheckWinBtn.Content = L["Boost.CheckWinBtn"];
        StabilityTitle.Text = L["Boost.StabilityTitle"];
        StabilityDesc.Text = L["Boost.StabilityDesc"];
        AnalyzeBtn.Content = L["Boost.Analyze"];
        OpenGameModeBtn.Content = L["Boost.GameMode"];
        OpenSetupModesBtn.Content = L["Boost.AppModes"];
        OpenSecurityBtn.Content = L["Boost.SecurityOpen"];
        StabilityLimitsText.Text = L["Boost.StabilityLimits"];
        FirewallBtn.Content = L["Boost.FirewallOpen"];
        FirewallStatus.Visibility = Visibility.Visible;
        SessionTitle.Text = L["Boost.SessionTitle"];
        SessionDesc.Text = L["Boost.SessionDesc"];
        ApplySessionCheck.Content = L["Boost.ApplySession"];
        PreventThrottleCheck.Content = L["Boost.PowerPlan"];
        PowerPlanModeLabel.Text = L["Boost.PowerPlanMode"];
        PowerPlanModeHint.Text = L["Boost.PowerPlanHint"];
        PowerPlanCombo.Items.Clear();
        PowerPlanCombo.Items.Add(new ComboBoxItem { Content = L["Boost.PowerPlanHigh"], Tag = "high" });
        PowerPlanCombo.Items.Add(new ComboBoxItem { Content = L["Boost.PowerPlanUltimate"], Tag = "ultimate" });
        PowerPlanCombo.SelectedIndex = BoostLabService.NormalizePowerPlanMode(state.Settings.PowerPlanMode) == "ultimate" ? 1 : 0;
        MouseFixCheck.Content = L["Boost.MouseFix"];
        PriorityLabel.Text = L["Boost.Priority"];
        CpusLabel.Text = L["Boost.LogicalCpus"];
        StartBtn.Content = L["Boost.StartGuard"];
        StopBtn.Content = L["Boost.StopGuard"];
        SignInAutostartCheck.Content = L["Boost.SignIn"];
        CacheTitle.Text = L["Boost.CacheTitle"];
        ScanBtn.Content = L["Boost.ScanCache"];
        CleanBtn.Content = L["Boost.CleanCache"];
        LogTitle.Text = L["Boost.EventLog"];

        ApplySessionCheck.IsChecked = state.Settings.ApplySessionSettingsOnOptimize;
        PreventThrottleCheck.IsChecked = state.Settings.PreventPowerThrottling;
        MouseFixCheck.IsChecked = state.Settings.DisableMouseAccelerationInSession;
        ApplySessionCheck.Click += OnSessionToggleChanged;
        PreventThrottleCheck.Click += OnSessionToggleChanged;
        MouseFixCheck.Checked += OnMouseFixToggle;
        MouseFixCheck.Unchecked += OnMouseFixToggle;
        CpuSpecBox.Text = state.Settings.LogicalCpusSpec;
        SignInAutostartCheck.IsChecked = SystemIntegrationService.IsGuardAutostartEnabled();
        UpdateFirewallStatus(SystemIntegrationService.CheckFirewallPublicEnabled());

        foreach (ComboBoxItem item in PriorityCombo.Items)
            if (item.Content?.ToString() == state.Settings.EnginePriority) { PriorityCombo.SelectedItem = item; break; }
        if (PriorityCombo.SelectedIndex < 0) PriorityCombo.SelectedIndex = 0;

        UpdateButtons(state.SessionGuard.IsRunning);
        HookGuardEvents();
        // The view instance is cached by MainWindow, so events must be re-attached on every Loaded.
        Loaded += (_, _) =>
        {
            HookGuardEvents();
            UpdateButtons(state.SessionGuard.IsRunning);
        };
        Unloaded += (_, _) => UnhookGuardEvents();
    }

    private void HookGuardEvents()
    {
        if (_guardEventsHooked) return;
        var guard = App.State.SessionGuard;
        guard.LogMessage += OnLog;
        guard.StateChanged += OnGuardState;
        _guardEventsHooked = true;
    }

    private void UnhookGuardEvents()
    {
        if (!_guardEventsHooked) return;
        var guard = App.State.SessionGuard;
        guard.LogMessage -= OnLog;
        guard.StateChanged -= OnGuardState;
        _guardEventsHooked = false;
    }

    private void OnLog(string line) => Dispatcher.BeginInvoke(() =>
    {
        LogBox.AppendText(line + Environment.NewLine);
        LogBox.ScrollToEnd();
    });

    private void OnGuardState(bool active) => Dispatcher.BeginInvoke(() => UpdateButtons(active));

    private void UpdateButtons(bool active)
    {
        var rtl = App.State.L.IsRtl;
        StartBtn.IsEnabled = !active;
        StopBtn.IsEnabled = active || App.State.SessionGuard.HasPendingUnrestoredSession();
        GuardStateText.Text = active
            ? (rtl ? "حارس الجلسة مُفعّل الآن (يراقب GameLoop)." : "Session boost is ACTIVE (monitoring GameLoop).")
            : (rtl ? "حارس الجلسة متوقف." : "Session boost is off.");
    }

    private void OnMouseFixToggle(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        var s = App.State.Settings;
        s.DisableMouseAccelerationInSession = MouseFixCheck.IsChecked == true;
        s.UpdatedAt = DateTimeOffset.UtcNow;
        App.State.Store.Save("settings.json", s);
    }

    private void OnSessionToggleChanged(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        var s = App.State.Settings;
        s.ApplySessionSettingsOnOptimize = ApplySessionCheck.IsChecked == true;
        s.PreventPowerThrottling = PreventThrottleCheck.IsChecked == true;
        s.PowerPlanMode = BoostLabService.NormalizePowerPlanMode((PowerPlanCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString());
        s.EnginePriority = (PriorityCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? s.EnginePriority;
        s.LogicalCpusSpec = CpuSpecBox.Text.Trim();
        s.UpdatedAt = DateTimeOffset.UtcNow;
        App.State.Store.Save("settings.json", s);
    }

    private async void OnLowInputDelay(object sender, RoutedEventArgs e)
    {
        var state = App.State;
        var rtl = state.L.IsRtl;
        var profile = (PresetCatalog.DisplayPresets.FirstOrDefault(p => p.Id == "esports-1080p-120") ?? PresetCatalog.DisplayPresets[0]).Clone();
        LowDelayBtn.IsEnabled = false;
        OnLog($"[{DateTime.Now:HH:mm:ss}] {(rtl ? "جاري تطبيق ملف أقل زمن استجابة (1080p Smooth 120 FPS) عبر مسار التطبيق الموحّد..." : "Applying Low Input Delay profile (1080p Smooth 120 FPS) through the unified apply pipeline...")}");
        try
        {
            var flow = await state.ApplyDisplayProfileAsync(profile, restartIfRunning: true, importKeymap: state.Settings.IncludeKeymapOnApply);
            PriorityCombo.SelectedIndex = 0; // Above Normal
            state.Settings.EnginePriority = "Above Normal";
            state.Settings.UpdatedAt = DateTimeOffset.UtcNow;
            state.Store.Save("settings.json", state.Settings);
            OnLog($"[{DateTime.Now:HH:mm:ss}] {(rtl ? "ملف أقل زمن استجابة" : "Low Input Delay profile")}: {flow.ApplyResult.Message}");
            if (flow.LogCheck.Length > 0) OnLog($"[{DateTime.Now:HH:mm:ss}] {flow.LogCheck}");
            state.NotifyStatus(flow.ApplyResult.Success
                ? (rtl ? "تم تطبيق ملف أقل زمن استجابة والتحقق منه في طبقة المحاكي." : "Low Input Delay profile applied & verified (emulator layer).")
                : flow.ApplyResult.Message);
        }
        catch (Exception ex)
        {
            OnLog($"[{DateTime.Now:HH:mm:ss}] {ex.Message}");
            state.NotifyStatus(ex.Message);
        }
        finally
        {
            LowDelayBtn.IsEnabled = true;
        }
    }

    private void OnOpenWinSettings(object sender, RoutedEventArgs e) =>
        SystemIntegrationService.OpenWindowsUri("ms-settings:gaming-gamemode");

    private void OnOpenSetupModes(object sender, RoutedEventArgs e) =>
        (Window.GetWindow(this) as MainWindow)?.Navigate("settings");

    private void OnOpenSecurity(object sender, RoutedEventArgs e)
    {
        try { SystemIntegrationService.OpenWindowsUri("ms-settings:windowsdefender"); }
        catch (Exception ex) { OnLog($"[{DateTime.Now:HH:mm:ss}] {ex.Message}"); }
    }

    private async void OnAnalyzeStability(object sender, RoutedEventArgs e)
    {
        var state = App.State;
        var rtl = state.L.IsRtl;
        AnalyzeBtn.IsEnabled = false;
        StabilityReportText.Text = rtl ? "جاري تحليل استقرار الفريمات..." : "Analyzing frame stability...";
        try
        {
            var report = await Task.Run(() => FrameStabilityService.Analyze());
            StabilityReportText.Text = FormatStabilityReport(report, state.Settings, rtl);
            OnLog($"[{DateTime.Now:HH:mm:ss}] {(rtl ? "تحليل استقرار الفريمات: خطة الطاقة" : "Frame stability analysis: power plan")} = {report.PowerPlanName}");
        }
        catch (Exception ex)
        {
            StabilityReportText.Text = ex.Message;
        }
        finally
        {
            AnalyzeBtn.IsEnabled = true;
        }
    }

    private static string FormatStabilityReport(FrameStabilityReport r, AppSettings s, bool rtl)
    {
        string YesNo(bool? v) => v == null ? (rtl ? "غير معروف" : "Unknown") : (v == true ? (rtl ? "مفعّل" : "On") : (rtl ? "متوقف" : "Off"));
        var lines = new List<string>();
        lines.Add(rtl
            ? $"الذاكرة: متاح {r.FreeRamGb:F1} من {r.TotalRamGb:F1} GB"
            : $"RAM: {r.FreeRamGb:F1} GB free of {r.TotalRamGb:F1} GB");
        lines.Add((rtl ? "خطة الطاقة: " : "Power plan: ") + r.PowerPlanName +
                  (r.HighPerformancePlan ? (rtl ? " (عالي الأداء)" : " (High performance)") : (rtl ? " (ليست عالية الأداء)" : " (not High performance)")));
        lines.Add((rtl ? "تحديث الشاشة: " : "Monitor refresh: ") + (r.RefreshHz > 0 ? $"{r.RefreshHz} Hz" : (rtl ? "غير معروف" : "Unknown")));
        lines.Add((rtl ? "Game Mode: " : "Windows Game Mode: ") + YesNo(r.GameModeEnabled));
        lines.Add((rtl ? "Game DVR (تسجيل الخلفية): " : "Game DVR background capture: ") + YesNo(r.GameDvrEnabled));
        lines.Add((rtl ? "قرص النظام: " : "System drive: ") +
                  (r.SystemDriveIsHdd == true ? (rtl ? "HDD — قد يسبب تقطيعاً أثناء تحميل الأصول" : "HDD — asset streaming can cause stutter")
                   : r.SystemDriveIsHdd == false ? (rtl ? "SSD" : "SSD")
                   : (rtl ? "نوع القرص غير معروف" : "drive type unknown")));
        lines.Add((rtl ? "عمليات GameLoop النشطة: " : "GameLoop processes running: ") + r.GameLoopProcessCount);

        if (r.TopConsumers.Count > 0)
        {
            lines.Add(rtl ? "أكبر مستهلكي الذاكرة (بدون GameLoop):" : "Top memory consumers (excluding GameLoop):");
            foreach (var c in r.TopConsumers)
                lines.Add($"  • {c.Name} ×{c.Instances}: {c.WorkingSetMb:F0} MB");
        }
        else
        {
            lines.Add(rtl ? "لا توجد تطبيقات خلفية كبيرة (>150 MB)." : "No large background apps (>150 MB) found.");
        }

        var tips = new List<string>();
        if (!r.HighPerformancePlan) tips.Add(rtl ? "فعّل Prevent engine power throttling ثم Tune running engines لتبديل خطة الطاقة أثناء الجلسة." : "Enable Prevent engine power throttling, then Tune running engines to switch the power plan for the session.");
        if (r.GameDvrEnabled == true) tips.Add(rtl ? "قد يضيف Game DVR حملاً على التسجيل؛ أوقفه من إعدادات Game Mode إن كنت لا تسجل." : "Game DVR can add capture overhead; turn it off from Game Mode settings if you do not record.");
        if (r.GameModeEnabled == false) tips.Add(rtl ? "Windows Game Mode متوقف — فعّله لتقليل مقاطعات الخلفية." : "Windows Game Mode is off — enable it to reduce background interruptions.");
        if (r.SystemDriveIsHdd == true) tips.Add(rtl ? "تثبيت GameLoop على SSD يقلل التقطيع بشكل ملموس." : "Installing GameLoop on an SSD noticeably reduces asset-streaming stutter.");
        if (r.FreeRamGb > 0 && r.TotalRamGb > 0 && r.FreeRamGb / r.TotalRamGb < 0.12) tips.Add(rtl ? "الذاكرة المتاحة منخفضة — أغلق التطبيقات الثقيلة أو خفّض تخصيص RAM من Display → Engine." : "Free RAM is low — close heavy apps or lower the emulator RAM allocation in Display → Engine.");
        if (r.ObsRunning && !s.ObsFriendlyMode) tips.Add(rtl ? "OBS يعمل ووضع OBS Friendly غير مفعّل — فعّله من Health & Setup." : "OBS is running while OBS-friendly mode is off — enable it in Health & Setup.");
        if (r.DiscordRunning && !s.DiscordFriendlyMode) tips.Add(rtl ? "Discord يعمل ووضع Discord Friendly غير مفعّل — فعّله من Health & Setup." : "Discord is running while Discord-friendly mode is off — enable it in Health & Setup.");
        if (r.ChromeRunning && !s.ChromeFriendlyMode) tips.Add(rtl ? "Chrome/Edge يعمل ووضع Chrome Friendly غير مفعّل — فعّله من Health & Setup." : "Chrome/Edge is running while Chrome-friendly mode is off — enable it in Health & Setup.");
        if (r.RefreshHz > 0 && r.RefreshHz < 60) tips.Add(rtl ? "معدل تحديث الشاشة أقل من 60Hz — قد يبدو اللعب غير سلس حتى لو كانت FPS مرتفعة." : "Monitor refresh is below 60 Hz — gameplay can look unsmooth even at high FPS.");

        if (tips.Count > 0)
        {
            lines.Add(string.Empty);
            lines.Add(rtl ? "اقتراحات (اختيارية):" : "Suggestions (optional):");
            lines.AddRange(tips.Select(t => "  → " + t));
        }
        lines.Add(string.Empty);
        lines.Add(rtl
            ? "الحرارة: غير متاحة بدون تعريف kernel — الأداة لا تقرأ حرارة CPU/GPU ولا تثبّت تعريفات."
            : "Thermals: unavailable without a kernel driver — NITRO TAC does not read CPU/GPU temperatures and installs no drivers.");
        return string.Join(Environment.NewLine, lines);
    }

    private void OnStartGuard(object sender, RoutedEventArgs e)
    {
        var state = App.State;
        var rtl = state.L.IsRtl;
        state.Settings.ApplySessionSettingsOnOptimize = ApplySessionCheck.IsChecked == true;
        state.Settings.PreventPowerThrottling = PreventThrottleCheck.IsChecked == true;
        state.Settings.PowerPlanMode = BoostLabService.NormalizePowerPlanMode((PowerPlanCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString());
        state.Settings.DisableMouseAccelerationInSession = MouseFixCheck.IsChecked == true;
        state.Settings.EnginePriority = (PriorityCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Above Normal";
        state.Settings.LogicalCpusSpec = CpuSpecBox.Text.Trim();
        state.Settings.UpdatedAt = DateTimeOffset.UtcNow;
        state.Store.Save("settings.json", state.Settings);

        var (_, mask) = state.BuildBoostOptionsFromSettings();
        if (state.Settings.LogicalCpusSpec.Length > 0)
        {
            if (mask > 0)
                OnLog($"[{DateTime.Now:HH:mm:ss}] Parsed Logical CPUs mask: 0x{mask:X}");
            else
                OnLog($"[{DateTime.Now:HH:mm:ss}] {(rtl ? "صيغة الأنوية غير صالحة — سيتم استخدام النطاق التلقائي." : "Invalid Logical CPUs format — using automatic affinity mask.")}");
        }

        // Optionally keep OBS / Discord / Chrome at Normal priority when toggled
        if (state.Settings.ObsFriendlyMode) SystemIntegrationService.TuneBackgroundAppPriority("obs64", ProcessPriorityClass.Normal);
        if (state.Settings.DiscordFriendlyMode) SystemIntegrationService.TuneBackgroundAppPriority("Discord", ProcessPriorityClass.Normal);
        if (state.Settings.ChromeFriendlyMode) SystemIntegrationService.TuneBackgroundAppPriority("chrome", ProcessPriorityClass.Normal);

        state.StartSessionGuardFromSettings();
        state.NotifyStatus(rtl ? "تم تشغيل حارس الجلسة." : "Session Guard started.");
    }

    private async void OnStopGuard(object sender, RoutedEventArgs e)
    {
        StopBtn.IsEnabled = false;
        try
        {
            var summary = await Task.Run(() => App.State.SessionGuard.StopAndRestore());
            App.State.NotifyStatus(summary);
        }
        catch (Exception ex)
        {
            App.State.NotifyStatus(ex.Message);
        }
        finally
        {
            UpdateButtons(App.State.SessionGuard.IsRunning);
        }
    }

    private void OnSignInAutostartToggle(object sender, RoutedEventArgs e)
    {
        var exe = Environment.ProcessPath ?? string.Empty;
        var (ok, msg) = SystemIntegrationService.SetGuardAutostart(SignInAutostartCheck.IsChecked == true, exe);
        App.State.Settings.StartGuardAtSignIn = ok && SignInAutostartCheck.IsChecked == true;
        App.State.Store.Save("settings.json", App.State.Settings);
        OnLog($"[{DateTime.Now:HH:mm:ss}] {msg}");
    }

    private void UpdateFirewallStatus(bool enabled)
    {
        var L = App.State.L;
        FirewallStatus.Text = enabled ? L["Boost.FirewallOn"] : L["Boost.FirewallOff"];
        FirewallStatus.Foreground = enabled
            ? (System.Windows.Media.Brush)FindResource("AccentBrightBrush")
            : (System.Windows.Media.Brush)FindResource("TextMutedBrush");
    }

    private void OnOpenFirewallSettings(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("control.exe", "/name Microsoft.Firewall") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            OnLog($"[{DateTime.Now:HH:mm:ss}] {ex.Message}");
        }
    }

    private async void OnScanCache(object sender, RoutedEventArgs e)
    {
        var rtl = App.State.L.IsRtl;
        ScanBtn.IsEnabled = false;
        CacheStatus.Text = rtl ? "جاري فحص الكاش..." : "Scanning cache...";
        try
        {
            _lastScan = await Task.Run(() => BoostLabService.ScanCache(App.State.InstallInfo));
            CacheStatus.Text = _lastScan.Exists
                ? $"{_lastScan.FolderPath} — {_lastScan.FileCount} file(s), {_lastScan.TotalBytes / (1024.0 * 1024.0):F1} MB"
                : "GameLoop cache folder not detected.";
        }
        catch (Exception ex)
        {
            CacheStatus.Text = ex.Message;
        }
        finally
        {
            ScanBtn.IsEnabled = true;
        }
    }

    private async void OnCleanCache(object sender, RoutedEventArgs e)
    {
        var L = App.State.L;
        CleanBtn.IsEnabled = false;
        try
        {
            if (_lastScan == null)
                _lastScan = await Task.Run(() => BoostLabService.ScanCache(App.State.InstallInfo));
            if (_lastScan.FileCount == 0)
            {
                CacheStatus.Text = L.IsRtl ? "الكاش نظيف بالفعل." : "Cache is already clean.";
                return;
            }
            if (!NitroDialog.ShowConfirm(
                L.IsRtl
                    ? $"حذف {_lastScan.FileCount} ملف مؤقت ({_lastScan.TotalBytes / (1024.0 * 1024.0):F1} MB) من كاش GameLoop و %TEMP% و Windows Temp؟"
                    : $"Delete {_lastScan.FileCount} temporary file(s) ({_lastScan.TotalBytes / (1024.0 * 1024.0):F1} MB) from GameLoop, %TEMP%, and Windows Temp?",
                "NITRO TAC — Cache Cleanup", Window.GetWindow(this))) return;
            var (deleted, freed, skipped) = await Task.Run(() => BoostLabService.CleanCache(App.State.InstallInfo));
            CacheStatus.Text = L.IsRtl
                ? $"تم حذف {deleted} ملف، وتحرير {freed / (1024.0 * 1024.0):F1} MB ({skipped} قيد الاستخدام/تم تخطيه)."
                : $"Deleted {deleted} file(s), freed {freed / (1024.0 * 1024.0):F1} MB ({skipped} in use/skipped).";
            _lastScan = null;
        }
        catch (Exception ex)
        {
            CacheStatus.Text = ex.Message;
        }
        finally
        {
            CleanBtn.IsEnabled = true;
        }
    }
}
