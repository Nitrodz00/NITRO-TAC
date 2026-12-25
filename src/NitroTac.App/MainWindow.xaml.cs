using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using NitroTac.App.Views;
using NitroTac.Core.Models;
using NitroTac.Core.Services;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace NitroTac.App;

public partial class MainWindow : Window
{
    private string _currentTag = "home";
    private bool _allowRealClose;
    private bool _trayHintShown;
    private Forms.NotifyIcon? _trayIcon;
    private Forms.ToolStripMenuItem? _trayOpen,
        _trayCheck,
        _trayBoost,
        _trayExit;
    private readonly Dictionary<string, UserControl> _viewCache = new();
    private readonly List<(System.Windows.Shapes.Ellipse Flake, double Vx, double Vy)> _snowflakes = new();
    private bool _snowEnabled;
    private bool _snowPositioned;

    public MainWindow()
    {
        InitializeComponent();

        Title = $"NITRO TAC {AppInfo.DisplayVersion} — GameLoop Optimization Center";

        var state = App.State;
        state.L.LanguageChanged += OnLanguageChanged;
        state.StatusMessage += msg => Dispatcher.Invoke(() => StatusText.Text = msg);
        state.SessionGuard.StateChanged += active => Dispatcher.Invoke(() => UpdateGuardBadge(active));
        state.InstallInfoChanged += () => Dispatcher.Invoke(UpdateInstallBadge);

        SetupTrayIcon();
        ApplyLocalization();
        UpdateGuardBadge(state.SessionGuard.IsRunning);
        UpdateInstallBadge();
        Navigate("home");
        StartScanLineAnimations();
        InitSnow();

        Loaded += (_, _) =>
        {
            CheckPendingSessionRecovery();
            RandomizeSnowPositions();
        };
        Closed += (_, _) =>
        {
            _snowEnabled = false;
            CompositionTarget.Rendering -= OnSnowRendering;
        };
        SourceInitialized += (_, _) =>
        {
            var source = (HwndSource)PresentationSource.FromVisual(this)!;
            source.AddHook(MaximizeBoundsHook);
        };
        StateChanged += (_, _) =>
        {
            MaxBtn.Content = WindowState == WindowState.Maximized ? "❐" : "☐";
        };
        Closing += (_, e) =>
        {
            if (!_allowRealClose && App.State.Settings.MinimizeToTrayOnClose)
            {
                e.Cancel = true;
                HideToTray();
                return;
            }

            if (state.SessionGuard.IsRunning)
                state.SessionGuard.StopAndRestore();

            DisposeTrayIcon();

            // ShutdownMode is OnExplicitShutdown, so a normal close with tray-hiding disabled
            // must end the process explicitly instead of leaving it running without a window.
            if (!_allowRealClose)
                Dispatcher.BeginInvoke(new Action(() => Application.Current.Shutdown()));
        };
    }

    private void SetupTrayIcon()
    {
        try
        {
            var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "app-icon.ico");
            Drawing.Icon icon = File.Exists(iconPath)
                ? new Drawing.Icon(iconPath)
                : Drawing.SystemIcons.Application;

            var menu = new Forms.ContextMenuStrip();
            _trayOpen = new Forms.ToolStripMenuItem("Open NITRO TAC");
            _trayOpen.Click += (_, _) => Dispatcher.Invoke(RestoreFromTray);

            _trayCheck = new Forms.ToolStripMenuItem("PC Check");
            _trayCheck.Click += (_, _) => Dispatcher.Invoke(() => { RestoreFromTray(); Navigate("check"); });

            _trayBoost = new Forms.ToolStripMenuItem("Boost Lab / Session Guard");
            _trayBoost.Click += (_, _) => Dispatcher.Invoke(() => { RestoreFromTray(); Navigate("boost"); });

            _trayExit = new Forms.ToolStripMenuItem("Exit NITRO TAC");
            _trayExit.Click += (_, _) => Dispatcher.Invoke(ForceExit);

            menu.Items.Add(_trayOpen);
            menu.Items.Add(_trayCheck);
            menu.Items.Add(_trayBoost);
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add(_trayExit);

            _trayIcon = new Forms.NotifyIcon
            {
                Text = "NITRO TAC — GameLoop Optimizer",
                Icon = icon,
                Visible = true,
                ContextMenuStrip = menu
            };
            _trayIcon.DoubleClick += (_, _) => Dispatcher.Invoke(RestoreFromTray);
        }
        catch { }
    }

    public void HideToTrayOnStartup()
    {
        Hide();
        _trayHintShown = true;
    }

    private void HideToTray()
    {
        Hide();
        if (_trayIcon != null && !_trayHintShown)
        {
            _trayHintShown = true;
            _trayIcon.ShowBalloonTip(
                2200,
                "NITRO TAC",
                App.State.L.IsRtl
                    ? "NITRO TAC ما زالت تعمل في الخلفية بجانب الساعة. انقر مرتين على الأيقونة لإظهارها."
                    : "NITRO TAC is still running in the background near the clock. Double-click the tray icon to reopen.",
                Forms.ToolTipIcon.Info);
        }
    }

    private void RestoreFromTray()
    {
        Show();
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;
        Activate();
    }

    private void ForceExit()
    {
        _allowRealClose = true;
        Close();
        Application.Current.Shutdown();
    }

    public void CloseForSmokeTest()
    {
        _allowRealClose = true;
        Close();
        Application.Current.Shutdown(0);
    }

    private void DisposeTrayIcon()
    {
        if (_trayIcon != null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _trayIcon = null;
        }
    }

    private void CheckPendingSessionRecovery()
    {
        if (App.IsSmokeTest) return;
        var state = App.State;
        if (!state.SessionGuard.HasPendingUnrestoredSession())
            return;

        var msg = state.L.IsRtl
            ? "تم اكتشاف جلسة سابقة من حارس الجلسة لم تُستعد إعداداتها. هل تريد استعادة إعدادات Windows الأصلية الآن؟"
            : "A previous Session Guard session was not restored. Restore original Windows settings now?";
        if (NitroDialog.ShowConfirm(msg, "NITRO TAC — Session Guard", this))
            state.NotifyStatus(state.SessionGuard.StopAndRestore());
    }

    private void StartScanLineAnimations()
    {
        try
        {
            var headerAnim = new DoubleAnimation(0, 1, TimeSpan.FromSeconds(3.4))
            {
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            var footerAnim = new DoubleAnimation(0, 1, TimeSpan.FromSeconds(2.7))
            {
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            // Drive the line's X offset from 0 to container width - line width via CompositionTarget-free approach:
            // animate the TranslateTransform with a relative offset using a Width-based trick: we animate an
            // additive offset on a second transform stack. Simplest reliable method: animate X across the
            // actual container width read at Loaded + SizeChanged.
            void Drive(TranslateTransform tf, FrameworkElement line, Border container, double duration)
            {
                double travel = Math.Max(1, container.ActualWidth - line.ActualWidth);
                var anim = new DoubleAnimation(0, travel, TimeSpan.FromSeconds(duration))
                {
                    RepeatBehavior = RepeatBehavior.Forever
                };
                tf.BeginAnimation(TranslateTransform.XProperty, anim);
            }

            var container1 = (Border)HeaderScanLine.Parent;
            var container2 = (Border)FooterScanLine.Parent;
            Drive(HeaderScanTransform, HeaderScanLine, container1, 3.4);
            Drive(FooterScanTransform, FooterScanLine, container2, 2.7);

            SizeChanged += (_, _) =>
            {
                try
                {
                    Drive(HeaderScanTransform, HeaderScanLine, container1, 3.4);
                    Drive(FooterScanTransform, FooterScanLine, container2, 2.7);
                }
                catch { }
            };
        }
        catch { }
    }

    private void OnLanguageChanged() => Dispatcher.Invoke(() =>
    {
        _viewCache.Clear();
        ApplyLocalization();
        Navigate(_currentTag);
    });

    private void ApplyLocalization()
    {
        var L = App.State.L;
        RootGrid.FlowDirection = L.IsRtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

        BrandTitle.Text = L["App.Title"];
        BrandSubtitle.Text = L["App.Subtitle"];
        FreeBadgeText.Text = L["App.FreeBadge"];

        NavHome.Content = L["Nav.Home"];
        NavDisplay.Content = L["Nav.Display"];
        NavDevice.Content = L["Nav.Device"];
        NavMouseKeys.Content = L["Nav.MouseKeys"];
        NavBoost.Content = L["Nav.BoostLab"];
        NavNetwork.Content = L["Nav.Network"];
        NavStorage.Content = L["Nav.Storage"];
        NavPcCheck.Content = L["Nav.PcCheck"];
        NavSettings.Content = L["Nav.Settings"];

        TopCloseGlBtn.Content = L.IsRtl ? "إغلاق GameLoop" : "Close GameLoop";
        TopClearCacheBtn.Content = L.IsRtl ? "مسح الكاش" : "Clear cache";
        TopMonitorBtn.Content = L.IsRtl ? "مراقبة النظام" : "System monitor";
        BottomAnalyzeText.Text = L.IsRtl ? "تحليل النظام" : "Analyze system";
        BottomApplyText.Text = L.IsRtl ? "تطبيق التحسينات" : "Apply optimization";
        BottomLaunchText.Text = L.IsRtl ? "تشغيل PUBG Mobile" : "Launch PUBG Mobile";
        CreateLogBtn.Content = L.IsRtl ? "إنشاء سجل" : "Create log";
        ExitAppBtn.Content = L.IsRtl ? "خروج نهائي" : "Exit NITRO TAC";
        QuickLangBtn.Content = L.IsRtl ? "English" : "العربية";

        if (_trayOpen != null) _trayOpen.Text = L.IsRtl ? "فتح NITRO TAC" : "Open NITRO TAC";
        if (_trayCheck != null) _trayCheck.Text = L.IsRtl ? "فحص الكمبيوتر" : "PC Check";
        if (_trayBoost != null) _trayBoost.Text = L.IsRtl ? "مختبر التسريع / حارس الجلسة" : "Boost Lab / Session Guard";
        if (_trayExit != null) _trayExit.Text = L.IsRtl ? "خروج من NITRO TAC" : "Exit NITRO TAC";
        if (_trayIcon != null)
            _trayIcon.Text = L.IsRtl ? "NITRO TAC — تحسين GameLoop" : "NITRO TAC — GameLoop Optimizer";

        UpdateGuardBadge(App.State.SessionGuard.IsRunning);
        UpdateInstallBadge();
        RefreshMusicUi();
    }

    private void RefreshMusicUi()
    {
        var L = App.State.L;
        var music = App.State.Music;
        var pct = MusicSettings.Percent(music.Volume) + "%";
        MusicSideLabel.Text = L.IsRtl ? "الموسيقى" : "Music";
        MusicSideStatus.Text = music.TrackAvailable
            ? (music.IsPlaying ? "▶ " : "■ ") + pct
            : (L.IsRtl ? "غير متوفر" : "N/A");
        MusicSideStatus.Foreground = (Brush)FindResource(music.IsPlaying ? "AccentBrightBrush" : "TextMutedBrush");
        MusicToggleBtn.Content = music.IsEnabled
            ? (L.IsRtl ? "إيقاف" : "Stop")
            : (L.IsRtl ? "تشغيل" : "Play");
        MusicToggleBtn.IsEnabled = music.TrackAvailable;
        MusicVolDownBtn.ToolTip = L.IsRtl ? "خفض الصوت" : "Volume down";
        MusicVolUpBtn.ToolTip = L.IsRtl ? "رفع الصوت" : "Volume up";
    }

    private void OnMusicToggle(object sender, RoutedEventArgs e)
    {
        App.State.ToggleMusic();
        RefreshMusicUi();
    }

    private void OnMusicVolumeDown(object sender, RoutedEventArgs e) => ChangeMusicVolume(-1);

    private void OnMusicVolumeUp(object sender, RoutedEventArgs e) => ChangeMusicVolume(1);

    private void ChangeMusicVolume(int direction)
    {
        App.State.StepMusicVolume(direction);
        RefreshMusicUi();
    }

    private void UpdateGuardBadge(bool active)
    {
        var L = App.State.L;
        GuardSideLabel.Text = $"{L["Home.Guard"]}: {(active ? L["Home.Active"] : L["Home.Idle"])}";
        GuardDot.Fill = (Brush)FindResource(active ? "SuccessBrush" : "TextMutedBrush");
    }

    private void UpdateInstallBadge()
    {
        var L = App.State.L;
        var info = App.State.InstallInfo;
        var (glCount, _) = HardwareTelemetryService.ReadGameLoopProcesses();
        if (info.Detected)
        {
            GameLoopSideLabel.Text = $"{L["Home.GameLoop"]}: {L["Home.Detected"]}";
            TopStatusPill.Text = glCount > 0
                ? (L.IsRtl ? $"GameLoop · يعمل ({glCount})" : $"GameLoop · running ({glCount})")
                : (L.IsRtl ? "GameLoop · مثبت (خامل)" : "GameLoop installed · idle");
            StatusDot.Fill = (Brush)FindResource("AccentBrightBrush");
        }
        else
        {
            GameLoopSideLabel.Text = $"{L["Home.GameLoop"]}: {L["Home.NotDetected"]}";
            TopStatusPill.Text = L.IsRtl ? "وضع المعاينة الآمن · غير مثبت" : "Preview mode · GameLoop not detected";
            StatusDot.Fill = (Brush)FindResource("WarningBrush");
        }
    }

    private void OnNavClick(object sender, RoutedEventArgs e)
    {
        if (sender == NavHome) Navigate("home");
        else if (sender == NavDisplay) Navigate("display");
        else if (sender == NavDevice) Navigate("device");
        else if (sender == NavMouseKeys) Navigate("input");
        else if (sender == NavBoost) Navigate("boost");
        else if (sender == NavNetwork) Navigate("network");
        else if (sender == NavStorage) Navigate("storage");
        else if (sender == NavPcCheck) Navigate("check");
        else if (sender == NavSettings) Navigate("settings");
    }

    private async void OnCreateLog(object sender, RoutedEventArgs e)
    {
        var L = App.State.L;
        CreateLogBtn.IsEnabled = false;
        try
        {
            var text = await Task.Run(() =>
                PcCheckService.FormatReportText(App.State.PcCheck.RunFullScan(App.State.InstallInfo)) +
                Environment.NewLine + Environment.NewLine +
                "=== NITRO TAC diagnostic events (this session) ===" + Environment.NewLine +
                DiagnosticLogger.FormatForReport());
            var logPath = App.State.Store.GetPath($"diagnostic_{DateTime.Now:yyyyMMdd_HHmmss}.log");
            await File.WriteAllTextAsync(logPath, text);
            var saved = L.IsRtl ? $"تم حفظ سجل التشخيص: {logPath}" : $"Diagnostic log saved: {logPath}";
            App.State.NotifyStatus(saved);
            NitroDialog.ShowInfo(saved, L.IsRtl ? "NITRO TAC — تم إنشاء السجل" : "NITRO TAC — Log Created", this);
        }
        catch (Exception ex)
        {
            App.State.NotifyStatus(ex.Message);
            NitroDialog.ShowInfo(ex.Message, "NITRO TAC", this);
        }
        finally
        {
            CreateLogBtn.IsEnabled = true;
        }
    }

    private void OnQuickLanguageToggle(object sender, RoutedEventArgs e)
    {
        App.State.Settings.Language = App.State.L.IsRtl ? "en" : "ar";
        App.State.SaveSettings();
    }

    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximizeRestore(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    // WindowStyle=None bypasses the default maximize bounds, letting the window slide under the
    // taskbar and off the monitor edges. Constrain maximization to the current monitor's work area.
    private static IntPtr MaximizeBoundsHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WM_GETMINMAXINFO = 0x0024;
        if (msg != WM_GETMINMAXINFO) return IntPtr.Zero;
        var monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
        var info = new MONITORINFO { cbSize = (uint)Marshal.SizeOf<MONITORINFO>() };
        if (GetMonitorInfo(monitor, ref info))
        {
            var mmi = Marshal.PtrToStructure<MINMAXINFO>(lParam);
            var work = info.rcWork;
            var screen = info.rcMonitor;
            mmi.ptMaxPosition.X = work.Left - screen.Left;
            mmi.ptMaxPosition.Y = work.Top - screen.Top;
            mmi.ptMaxSize.X = work.Right - work.Left;
            mmi.ptMaxSize.Y = work.Bottom - work.Top;
            Marshal.StructureToPtr(mmi, lParam, true);
            handled = true;
        }
        return IntPtr.Zero;
    }

    private const uint MONITOR_DEFAULTTONEAREST = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MINMAXINFO
    {
        public POINT ptReserved;
        public POINT ptMaxSize;
        public POINT ptMaxPosition;
        public POINT ptMinTrackSize;
        public POINT ptMaxTrackSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public uint cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    private void OnHideToTray(object sender, RoutedEventArgs e) => HideToTray();

    private void OnForceExit(object sender, RoutedEventArgs e) => ForceExit();

    private void OnOpenSettings(object sender, RoutedEventArgs e)
    {
        NavSettings.IsChecked = true;
        Navigate("settings");
    }

    private void OnQuickMonitor(object sender, RoutedEventArgs e)
    {
        NavHome.IsChecked = true;
        Navigate("home");
    }

    private async void OnCloseGameLoop(object sender, RoutedEventArgs e)
    {
        var L = App.State.L;
        var (running, _) = HardwareTelemetryService.ReadGameLoopProcesses();
        if (running > 0)
        {
            var confirm = L.IsRtl
                ? $"يوجد {running} عملية GameLoop قيد التشغيل (بما فيها خدمة GameLoopService إن كانت تعمل). سيتم إغلاقها جميعاً بالكامل. متابعة؟ (قد تفقد تقدماً غير محفوظ)"
                : $"{running} GameLoop process(es) are running (including the GameLoopService Windows service if active). Close everything completely? (Unsaved game progress may be lost)";
            if (!NitroDialog.ShowConfirm(confirm, "NITRO TAC", this)) return;
        }

        TopCloseGlBtn.IsEnabled = false;
        try
        {
            var res = await Task.Run(() => SystemIntegrationService.CloseGameLoopAll());
            UpdateInstallBadge();
            App.State.NotifyStatus(res.Message);
            if (res.RemainingProcesses.Count > 0 || res.ServiceRunning)
                NitroDialog.ShowInfo(res.Message, "NITRO TAC", this);
        }
        catch (Exception ex)
        {
            App.State.NotifyStatus($"Close GameLoop failed: {ex.Message}");
        }
        finally
        {
            TopCloseGlBtn.IsEnabled = true;
        }
    }

    private async void OnQuickClearCache(object sender, RoutedEventArgs e)
    {
        var L = App.State.L;
        var state = App.State;
        TopClearCacheBtn.IsEnabled = false;
        try
        {
            var scan = await Task.Run(() => BoostLabService.ScanCache(state.InstallInfo));
            if (scan.FileCount == 0)
            {
                state.NotifyStatus(L.IsRtl
                    ? "الكاش نظيف بالفعل — لا توجد ملفات مؤقتة للحذف."
                    : "Cache is already clean — no removable temp files found.");
                return;
            }
            var mb = scan.TotalBytes / (1024.0 * 1024.0);
            var confirm = L.IsRtl
                ? $"حذف {scan.FileCount} ملف مؤقت ({mb:F1} MB) من كاش GameLoop و %TEMP% و Windows Temp؟"
                : $"Delete {scan.FileCount} temporary file(s) ({mb:F1} MB) from GameLoop cache, %TEMP%, and Windows Temp?";
            if (!NitroDialog.ShowConfirm(confirm, "NITRO TAC", this)) return;

            var (deleted, freed, skipped) = await Task.Run(() => BoostLabService.CleanCache(state.InstallInfo));
            var freedMb = freed / (1024.0 * 1024.0);
            state.NotifyStatus(deleted > 0
                ? (L.IsRtl
                    ? $"تم تنظيف الكاش: حذف {deleted} ملف ({freedMb:F1} MB)، تخطي {skipped} قيد الاستخدام."
                    : $"Cache cleared: {deleted} file(s) removed ({freedMb:F1} MB freed), {skipped} in use/skipped.")
                : (L.IsRtl
                    ? "لم يتم حذف أي ملف — جميع الملفات قيد الاستخدام."
                    : "No files were deleted — all files are currently in use."));
        }
        catch (Exception ex)
        {
            state.NotifyStatus(L.IsRtl ? $"فشل تنظيف الكاش: {ex.Message}" : $"Cache clear failed: {ex.Message}");
        }
        finally
        {
            TopClearCacheBtn.IsEnabled = true;
        }
    }

    private void OnBottomAnalyze(object sender, RoutedEventArgs e)
    {
        NavPcCheck.IsChecked = true;
        Navigate("check");
    }

    private async void OnBottomApply(object sender, RoutedEventArgs e)
    {
        var state = App.State;
        var rtl = state.L.IsRtl;
        var profile = state.GetPendingDisplay();
        var window = state.GetPendingWindow();
        var savedDisplay = state.GetBaselineDisplay();
        var savedWindow = state.GetBaselineWindow();
        var device = state.GetPendingDevice();
        var savedDevice = state.DeviceConfig.LoadProfile();
        var applyPubg = state.Settings.ApplyPubgInGameOnApply;
        var (monitorW, monitorH, _) = SystemIntegrationService.GetMonitorDisplayMode();
        var diffs = UnifiedOptimizationPlanner.BuildLiveDiff(savedDisplay, profile, savedWindow, window, device, savedDevice);
        var warnings = UnifiedOptimizationPlanner.BuildWarnings(profile, window, device, profile.RenderApi,
            state.PrimaryGpuName, applyPubg, state.Settings.IncludeKeymapOnApply, monitorW, monitorH).ToList();
        warnings.AddRange(state.DeviceConfig.ValidateAgainstHost(device, Environment.ProcessorCount, HardwareTelemetryService.ReadMemory().TotalGb).Warnings);
        var pubgReq = applyPubg ? UnifiedOptimizationPlanner.BuildPubgRequest(profile) : null;

        var lines = new List<string>
        {
            rtl ? "مراجعة نهائية — Apply optimization" : "Final review — Apply optimization",
            string.Empty
        };
        if (diffs.Count == 0)
        {
            lines.Add(rtl
                ? "لا توجد تغييرات جديدة مقارنة بالإعدادات المحفوظة."
                : "No new changes compared with the saved settings.");
        }
        else
        {
            lines.Add(rtl ? $"{diffs.Count} تغيير(ات):" : $"{diffs.Count} change(s):");
            lines.AddRange(diffs.Select(d => $"• {d.Key}: {d.OldValue}  →  {d.NewValue}"));
        }
        if (pubgReq != null)
        {
            lines.Add(string.Empty);
            lines.Add((rtl ? "• PUBG GRAPHICS (ADB): " : "• PUBG GRAPHICS (ADB): ") +
                      UnifiedOptimizationPlanner.DescribePubgRequest(profile));
        }
        if (warnings.Count > 0)
        {
            lines.Add(string.Empty);
            lines.Add(rtl ? "تحذيرات التوافق:" : "Compatibility warnings:");
            lines.AddRange(warnings.Select(w => "! " + w));
        }
        lines.Add(string.Empty);
        lines.Add(rtl
            ? "سيتم أثناء التطبيق: إن كان GameLoop يعمل — إغلاق GameLoop بالكامل (العمليات + الخدمة)، ثم كتابة إعدادات المحاكي وGPU وتخصيص CPU/RAM والتحقق منها، وتطبيق ضبط الجلسة من Boost Lab إن كان مفعّلاً، ثم كتابة المخطط والتحقق منه، ثم إعادة تشغيل PUBG إن كان يعمل أو GameLoop فقط، ثم تعديل Active.sav إن وُجدت إعدادات PUBG. إن كان GameLoop مغلقاً تُكتب الإعدادات الآن، ويُطبَّق تعديل PUBG عند ضغط Launch PUBG Mobile. لا تُعتبر سجلات المحاكي دليلاً على HDR أو 120 FPS."
            : "Apply will: if GameLoop is running — fully close GameLoop (processes + service), write and read-back verify emulator + GPU settings and CPU/RAM allocation, apply Boost Lab session tuning when enabled, write and verify the keymap, then relaunch PUBG if it was running or restart GameLoop, then patch Active.sav when PUBG GRAPHICS is set. If GameLoop is closed, settings are written now and the PUBG patch is applied when you press Launch PUBG Mobile. Emulator logs are never treated as proof of HDR or 120 FPS.");

        if (!NitroDialog.ShowConfirm(string.Join(Environment.NewLine, lines), "NITRO TAC — Apply optimization", this))
            return;

        BottomApplyBtn.IsEnabled = false;
        try
        {
            state.NotifyStatus(rtl
                ? "جارٍ تطبيق الإعدادات (إغلاق GameLoop بالكامل إن كان يعمل ثم إعادة التشغيل)..."
                : "Applying settings (fully closing GameLoop if running, then relaunching)...");
            var outcome = await state.ApplyUnifiedOptimizationAsync(profile, window, applyPubg,
                msg => Dispatcher.BeginInvoke(() => state.NotifyStatus(msg)), deviceProfile: device);
            state.NotifyStatus(outcome.Success
                ? (rtl ? "تم Apply optimization بنجاح." : "Apply optimization completed successfully.")
                : (rtl ? "اكتمل Apply optimization مع وجود مشاكل." : "Apply optimization finished with problems."));
            UpdateInstallBadge();
            NitroDialog.ShowInfo(outcome.Summary, "NITRO TAC", this);
        }
        finally
        {
            BottomApplyBtn.IsEnabled = true;
        }
    }

    private async void OnBottomLaunch(object sender, RoutedEventArgs e)
    {
        var state = App.State;
        var target = PresetCatalog.GameTargets[0];
        BottomLaunchBtn.IsEnabled = false;
        try
        {
            state.NotifyStatus(state.L.IsRtl ? "جارٍ تشغيل PUBG Mobile..." : "Launching PUBG Mobile...");
            var outcome = await state.LaunchPubgAndApplyPendingAsync(target,
                msg => Dispatcher.BeginInvoke(() => state.NotifyStatus(msg)));
            state.NotifyStatus(outcome.Summary);
            UpdateInstallBadge();
            if (!outcome.Success || outcome.PubgInGameApplied || outcome.PubgInGameQueued)
                NitroDialog.ShowInfo(outcome.Summary, "NITRO TAC", this);
        }
        finally
        {
            BottomLaunchBtn.IsEnabled = true;
        }
    }

    public void Navigate(string tag)
    {
        _currentTag = tag;

        // Home subscribes to live telemetry; keep it fresh. Other screens are cached to preserve
        // unsaved edits and avoid re-creating controls on every navigation.
        UserControl view;
        if (tag == "home" || !_viewCache.TryGetValue(tag, out var cached))
        {
            view = tag switch
            {
                "home" => new HomeView(this),
                "display" => new DisplayView(),
                "device" => new DeviceView(),
                "input" => new MouseKeysView(),
                "boost" => new BoostLabView(),
                "network" => new NetworkView(),
                "storage" => new StorageView(),
                "check" => new PcCheckView(),
                "settings" => new SettingsView(),
                _ => new HomeView(this)
            };
            if (tag != "home") _viewCache[tag] = view;
        }
        else
        {
            view = cached;
        }

        ViewHost.Content = view;

        var fade = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(210));
        var slide = new DoubleAnimation(10.0, 0.0, TimeSpan.FromMilliseconds(210))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        ViewHost.BeginAnimation(OpacityProperty, fade);
        ViewSlideTransform.BeginAnimation(TranslateTransform.YProperty, slide);
    }

    private void InitSnow()
    {
        _snowEnabled = true;
        var rand = new Random();
        for (int i = 0; i < 60; i++)
        {
            var flake = new System.Windows.Shapes.Ellipse
            {
                Width = rand.Next(2, 6),
                Height = rand.Next(2, 6),
                Fill = Brushes.White,
                Opacity = rand.NextDouble() * 0.5 + 0.3
            };
            SnowCanvas.Children.Add(flake);
            _snowflakes.Add((flake,
                (rand.NextDouble() - 0.5) * 0.4,
                rand.NextDouble() * 1.5 + 0.4));
        }
        CompositionTarget.Rendering += OnSnowRendering;
        RandomizeSnowPositions();
    }

    private void RandomizeSnowPositions()
    {
        var w = SnowCanvas.ActualWidth;
        var h = SnowCanvas.ActualHeight;
        if (w <= 0 || h <= 0) return;
        var rand = new Random();
        for (int i = 0; i < _snowflakes.Count; i++)
        {
            var (flake, vx, vy) = _snowflakes[i];
            Canvas.SetLeft(flake, rand.NextDouble() * Math.Max(0, w - flake.Width));
            Canvas.SetTop(flake, rand.NextDouble() * Math.Max(0, h - flake.Height));
            _snowflakes[i] = (flake, vx, vy);
        }
        _snowPositioned = true;
    }

    private void OnSnowRendering(object? sender, EventArgs e)
    {
        if (!_snowEnabled) return;
        var w = SnowCanvas.ActualWidth > 0 ? SnowCanvas.ActualWidth : ActualWidth;
        var h = SnowCanvas.ActualHeight > 0 ? SnowCanvas.ActualHeight : ActualHeight;
        if (w <= 0 || h <= 0) return;
        if (!_snowPositioned) RandomizeSnowPositions();
        var rand = Random.Shared;
        for (int i = 0; i < _snowflakes.Count; i++)
        {
            var (flake, vx, vy) = _snowflakes[i];
            var x = Canvas.GetLeft(flake) + vx;
            var y = Canvas.GetTop(flake) + vy;
            if (y > h)
            {
                y = -flake.Height;
                x = rand.NextDouble() * Math.Max(0, w - flake.Width);
            }
            if (x < 0) x = w;
            if (x > w) x = 0;
            Canvas.SetLeft(flake, x);
            Canvas.SetTop(flake, y);
            _snowflakes[i] = (flake, vx, vy);
        }
    }
}
