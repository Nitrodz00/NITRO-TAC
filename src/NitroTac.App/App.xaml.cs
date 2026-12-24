using System.IO;
using System.Windows;
using System.Windows.Threading;
using NitroTac.App.ViewModels;
using NitroTac.App.Views;
using NitroTac.Core.Services;

namespace NitroTac.App;

public partial class App : Application
{
    public static AppContextState State { get; private set; } = null!;
    public static bool IsSmokeTest { get; private set; }
    private Mutex? _singleInstanceMutex;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Elevated helper mode for "Close GameLoop": runs silently inside NitroTac.exe (WinExe),
        // so Windows shows only the UAC prompt and never a PowerShell/console window.
        if (e.Args.Any(a => a.Equals(SystemIntegrationService.ElevatedCleanupArg, StringComparison.OrdinalIgnoreCase)))
        {
            var ok = false;
            try { ok = SystemIntegrationService.RunElevatedCleanupWorker(); }
            catch { }
            Shutdown(ok ? 0 : 1);
            return;
        }

        IsSmokeTest = e.Args.Any(a => a.Equals("--smoke-test", StringComparison.OrdinalIgnoreCase));
        var startInTray = IsSmokeTest || e.Args.Any(a => a.Equals("--tray", StringComparison.OrdinalIgnoreCase));
        var skipUpdateCheck = IsSmokeTest || e.Args.Any(a => a.Equals("--skip-update-check", StringComparison.OrdinalIgnoreCase));
        _singleInstanceMutex = new Mutex(true,
            IsSmokeTest ? @"Local\NitroTac_SingleInstance_Smoke_v1" : @"Local\NitroTac_SingleInstance_v1",
            out var createdNew);
        if (!createdNew)
        {
            if (!startInTray)
            {
                var rtl = State?.L.IsRtl == true;
                MessageBox.Show(
                    rtl ? "NITRO TAC يعمل بالفعل — استخدم النافذة أو أيقونة النظام الموجودة."
                        : "NITRO TAC is already running — use the existing window or tray icon.",
                    "NITRO TAC", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            Shutdown(0);
            return;
        }

        State = new AppContextState();
        if (!startInTray && !IsSmokeTest)
            State.Music.StartIfEnabled();

        DispatcherUnhandledException += (_, args) =>
        {
            try
            {
                var logPath = State?.Store.GetPath("error.log")
                    ?? Path.Combine(Path.GetTempPath(), "nitro_tac_error.log");
                File.AppendAllText(logPath,
                    $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {args.Exception}\n{new string('-', 60)}\n");
            }
            catch { }

            var rtl = State?.L.IsRtl == true;
            var message = rtl
                ? $"تمت معالجة خطأ غير متوقع بأمان:\n{args.Exception.Message}\n\nتم حفظ التفاصيل في %APPDATA%\\NITRO_TAC\\error.log"
                : $"Unexpected error handled safely:\n{args.Exception.Message}\n\nDetails saved to %APPDATA%\\NITRO_TAC\\error.log";
            MessageBox.Show(message, "NITRO TAC", MessageBoxButton.OK, MessageBoxImage.Warning);
            args.Handled = true;
        };

        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        Task<UpdateCheckResult>? updateCheckTask = null;
        if (!startInTray && !skipUpdateCheck)
        {
            var currentVersion = AppInfo.Version;
            updateCheckTask = UpdateService.CheckForUpdateAsync(currentVersion);
        }

        if (!startInTray && !IsSmokeTest && !State.Settings.QuickStartGuideCompleted)
        {
            var quickStart = new GuideQuickStartWindow();
            if (quickStart.ShowDialog() != true)
            {
                Shutdown(0);
                return;
            }
        }

        if (IsSmokeTest)
        {
            try
            {
                _ = new GuideWindow();
            }
            catch (Exception ex)
            {
                try
                {
                    File.AppendAllText(State.Store.GetPath("error.log"),
                        $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] Smoke test guide initialization failed: {ex}\n{new string('-', 60)}\n");
                }
                catch { }
                Shutdown(1);
                return;
            }
        }

        var main = new MainWindow();
        MainWindow = main;
        if (startInTray)
        {
            main.HideToTrayOnStartup();
            if (!IsSmokeTest && State.Settings.StartGuardAtSignIn)
                State.StartSessionGuardFromSettings();
            if (IsSmokeTest)
            {
                main.ShowInTaskbar = false;
                var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
                timer.Tick += (_, _) =>
                {
                    timer.Stop();
                    main.CloseForSmokeTest();
                };
                timer.Start();
            }
        }
        else
        {
            main.Show();
            if (updateCheckTask != null)
                _ = ShowStartupUpdateAsync(main, updateCheckTask);
        }
    }

    private async Task ShowStartupUpdateAsync(MainWindow main, Task<UpdateCheckResult> updateTask)
    {
        UpdateCheckResult check;
        try
        {
            check = await updateTask;
        }
        catch
        {
            return;
        }
        if (!check.Success || !check.UpdateAvailable || check.Release == null)
            return;

        try
        {
            var update = new UpdateWindow(check.Release)
            {
                Owner = main,
                WindowStartupLocation = WindowStartupLocation.CenterOwner
            };
            update.ShowDialog();
        }
        catch
        {
        }
        Shutdown(0);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            State?.Dispose();
        }
        catch { }
        try
        {
            _singleInstanceMutex?.ReleaseMutex();
        }
        catch { }
        _singleInstanceMutex?.Dispose();
        _singleInstanceMutex = null;
        base.OnExit(e);
    }
}
