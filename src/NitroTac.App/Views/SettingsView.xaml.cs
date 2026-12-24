using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using NitroTac.Core.Models;
using NitroTac.Core.Services;

namespace NitroTac.App.Views;

public partial class SettingsView : UserControl
{
    private bool _init = true;

    public SettingsView()
    {
        InitializeComponent();
        var state = App.State;
        var isAr = state.L.IsRtl;

        TitleText.Text = isAr ? "الإعداد والصحة" : "Health & Setup";
        DescText.Text = isAr
            ? "دليل البدء السريع، اختصارات سطح المكتب، اللغة، أوضاع أثناء اللعب (كلها مجانية)، وإدارة إقلاع GameLoop."
            : "Guide, desktop shortcuts, language, while-you-play app modes (all FREE), and GameLoop startup management.";
        GuideTitle.Text = isAr ? "دليل البدء السريع" : "Quick start guide";
        GuideDesc.Text = isAr ? "تعرّف على أماكن الإعدادات وكيف يحمي حارس الجلسة جهازك." : "Learn where every setting lives and how Session Guard protects your PC.";
        GuideBtn.Content = isAr ? "فتح الدليل" : "Open guide";
        QuickStartBtn.Content = isAr ? "فتح GUIDE QUICK START" : "Open GUIDE QUICK START";
        ShortcutTitle.Text = isAr ? "اختصار اللعبة على سطح المكتب" : "Desktop game shortcut";
        ShortcutDesc.Text = isAr
            ? "ينشئ اختصار PUBG MOBILE على سطح المكتب يفتح اللعبة مباشرة بدون المرور بواجهة متجر GameLoop، وبأيقونة اللعبة الأصلية."
            : "Creates a PUBG MOBILE Desktop shortcut that launches the game directly (skips GameLoop Market UI) with the real game icon.";
        ShortcutsCheck.Content = isAr ? "إنشاء اختصار PUBG MOBILE على سطح المكتب" : "Create PUBG MOBILE shortcut on Desktop";
        LangTitle.Text = isAr ? "لغة الواجهة" : "Display language";
        TrayOnCloseCheck.Content = isAr
            ? "إبقاء الأداة في علبة النظام عند الضغط على X (نقر مزدوج على الأيقونة للاستعادة)"
            : "Keep in system tray on X (double-click tray icon to reopen)";
        ObsModeCheck.Content = isAr ? "أولوية اللعبة أثناء تشغيل OBS" : "Keep game first while OBS streams";
        DiscordModeCheck.Content = isAr ? "أولوية اللعبة أثناء تشغيل Discord" : "Keep game first while Discord runs";
        ChromeModeCheck.Content = isAr ? "أولوية اللعبة أثناء تشغيل Chrome" : "Keep game first while Chrome runs";
        BlockAutoStartCheck.Content = isAr ? "منع تشغيل GameLoop تلقائياً" : "Block GameLoop auto-start";
        AutoBackupCheck.Content = isAr ? "نسخ احتياطي تلقائي قبل التطبيق" : "Auto-backup before applying changes";
        GlInstallTitle.Text = state.L["Settings.GlInstall"];
        LocateGlBtn.Content = state.L["Settings.LocateGl"];
        RefreshGlBtn.Content = state.L["Settings.RefreshGl"];
        StartupTitle.Text = state.L["Settings.StartupTitle"];
        StartupDesc.Text = isAr ? "منع إقلاع GameLoop تلقائياً عند تشغيل Windows." : "Prevent GameLoop from launching automatically when Windows boots.";
        SaveBtn.Content = state.L["Settings.Save"];
        OpenDataBtn.Content = state.L["Settings.OpenData"];
        UpdateTitle.Text = isAr ? "تحديثات التطبيق" : "Application updates";
        UpdateDesc.Text = isAr
            ? "تتحقق NITRO TAC من إصدارات GitHub عند التشغيل. عند توفر إصدار أحدث تُفتح نافذة تحديث إجبارية مع تفاصيل الإضافات."
            : "NITRO TAC checks GitHub Releases at startup. If a newer version exists, the mandatory update window opens with the full release notes.";
        CheckUpdateBtn.Content = isAr ? "التحقق من التحديثات" : "Check for updates";
        MusicTitle.Text = isAr ? "الموسيقى الخلفية" : "Background music";
        MusicDesc.Text = isAr
            ? "تبدأ الموسيقى المضمّنة تلقائياً مع تشغيل NITRO TAC. استخدم إيقاف/تشغيل وأزرار الصوت للتحكم بها، ويُحفظ اختيارك تلقائياً."
            : "Bundled music starts automatically with NITRO TAC. Use Stop/Play and the volume buttons to control it; your choice is saved.";
        var current = UpdateService.FormatVersion(UpdateService.NormalizeVersion(typeof(App).Assembly.GetName().Version ?? new Version(3, 1, 2)));
        VersionText.Text = isAr ? $"الإصدار المثبت: {current}" : $"Installed version: {current}";
        UpdateStatusText.Text = isAr ? "لم يتم التحقق بعد." : "Not checked yet.";

        LangCombo.SelectedIndex = state.Settings.Language == "ar" ? 1 : 0;
        AutoBackupCheck.IsChecked = state.Settings.AutoBackupBeforeApply;
        TrayOnCloseCheck.IsChecked = state.Settings.MinimizeToTrayOnClose;
        ObsModeCheck.IsChecked = state.Settings.ObsFriendlyMode;
        DiscordModeCheck.IsChecked = state.Settings.DiscordFriendlyMode;
        ChromeModeCheck.IsChecked = state.Settings.ChromeFriendlyMode;
        BlockAutoStartCheck.IsChecked = state.Settings.BlockGameLoopAutoStart;
        ShortcutsCheck.IsChecked = state.Settings.DesktopShortcutsEnabled;
        PathBox.Text = state.Settings.GameLoopInstallPathOverride ?? state.InstallInfo.RootPath ?? string.Empty;
        RefreshMusicUi();
        Loaded += (_, _) => RefreshMusicUi();
        _init = false;
    }

    private void RefreshMusicUi()
    {
        var state = App.State;
        var isAr = state.L.IsRtl;
        var music = state.Music;
        var pct = MusicSettings.Percent(music.Volume) + "%";
        MusicStateText.Text = !music.TrackAvailable
            ? (isAr ? "ملف الموسيقى غير موجود." : "Music file is not available.")
            : (music.IsPlaying
                ? (isAr ? $"قيد التشغيل · مستوى الصوت {pct}" : $"Playing · volume {pct}")
                : (isAr ? $"متوقفة · مستوى الصوت {pct}" : $"Stopped · volume {pct}"));
        MusicToggleBtn.Content = music.IsEnabled
            ? (isAr ? "إيقاف" : "Stop")
            : (isAr ? "تشغيل" : "Play");
        MusicToggleBtn.IsEnabled = music.TrackAvailable;
        MusicVolDownBtn.ToolTip = isAr ? "خفض الصوت" : "Volume down";
        MusicVolUpBtn.ToolTip = isAr ? "رفع الصوت" : "Volume up";
    }

    private void OnMusicToggle(object sender, RoutedEventArgs e)
    {
        var state = App.State;
        state.Music.Toggle();
        state.Settings.MusicPlaybackEnabled = state.Music.IsEnabled;
        state.Store.Save("settings.json", state.Settings);
        RefreshMusicUi();
    }

    private void OnMusicVolumeDown(object sender, RoutedEventArgs e) => ChangeMusicVolume(-1);

    private void OnMusicVolumeUp(object sender, RoutedEventArgs e) => ChangeMusicVolume(1);

    private void ChangeMusicVolume(int direction)
    {
        var state = App.State;
        state.Music.StepVolume(direction);
        state.Settings.MusicVolume = state.Music.Volume;
        state.Store.Save("settings.json", state.Settings);
        RefreshMusicUi();
    }

    private void OnLangChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_init) return;
        var next = (LangCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "en";
        if (App.State.Settings.Language == next) return;
        App.State.Settings.Language = next;
        App.State.SaveSettings();
    }

    private void OnOpenGuide(object sender, RoutedEventArgs e)
    {
        var win = new GuideWindow { Owner = Window.GetWindow(this) };
        win.ShowDialog();
    }

    private void OnOpenQuickStart(object sender, RoutedEventArgs e)
    {
        var win = new GuideQuickStartWindow
        {
            Owner = Window.GetWindow(this),
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        win.ShowDialog();
    }

    private void OnCreateShortcuts(object sender, RoutedEventArgs e)
    {
        var state = App.State;
        var isAr = state.L.IsRtl;
        var enabled = ShortcutsCheck.IsChecked == true;
        string msg;
        if (enabled)
        {
            if (!state.InstallInfo.Detected)
            {
                state.Settings.GameLoopInstallPathOverride = string.IsNullOrWhiteSpace(PathBox.Text) ? null : PathBox.Text.Trim();
                state.RefreshInstallInfo();
            }
            var install = state.InstallInfo;
            var target = PresetCatalog.GameTargets[0];
            var launcherExe = install.LauncherExe;
            if (!install.Detected || string.IsNullOrWhiteSpace(launcherExe) || !File.Exists(launcherExe))
            {
                ShortcutsCheck.IsChecked = false;
                state.Settings.DesktopShortcutsEnabled = false;
                msg = isAr
                    ? "لم يتم العثور على GameLoopLauncher.exe — حدّد مجلد GameLoop أولاً من بطاقة تثبيت GameLoop."
                    : "GameLoopLauncher.exe was not found — locate your GameLoop folder in the installation card first.";
                StatusText.Text = msg;
                state.NotifyStatus(msg);
                return;
            }

            var args = GameLoopDetector.DirectLaunchArgsFor(target, install);
            var icon = GameLoopDetector.GetGameIconPath(target.PackageName);
            var (ok, m) = SystemIntegrationService.CreateDesktopShortcut(
                "PUBG MOBILE",
                launcherExe,
                args,
                icon,
                "Launch PUBG Mobile directly via GameLoop (no market UI)");
            if (!ok)
            {
                ShortcutsCheck.IsChecked = false;
                state.Settings.DesktopShortcutsEnabled = false;
                msg = m;
            }
            else
            {
                msg = isAr
                    ? "تم إنشاء اختصار PUBG MOBILE على سطح المكتب — يفتح اللعبة مباشرة بدون فتح متجر GameLoop."
                    : "Created PUBG MOBILE Desktop shortcut — launches the game directly without opening GameLoop Market.";
            }
        }
        else
        {
            var removed = SystemIntegrationService.RemoveDesktopShortcut("PUBG MOBILE");
            SystemIntegrationService.RemoveDesktopShortcut("NITRO TAC");
            msg = isAr
                ? (removed ? "تم حذف اختصار PUBG MOBILE من سطح المكتب." : "لا يوجد اختصار PUBG MOBILE على سطح المكتب.")
                : (removed ? "PUBG MOBILE Desktop shortcut removed." : "No PUBG MOBILE shortcut was found on the Desktop.");
        }
        state.Settings.DesktopShortcutsEnabled = ShortcutsCheck.IsChecked == true;
        state.Store.Save("settings.json", state.Settings);
        StatusText.Text = msg;
        state.NotifyStatus(msg);
    }

    private void OnBlockAutoStart(object sender, RoutedEventArgs e)
    {
        var state = App.State;
        var isAr = state.L.IsRtl;
        var block = BlockAutoStartCheck.IsChecked == true;
        var (ok, msg) = SystemIntegrationService.SetGameLoopAutoStartBlocked(block);
        if (!ok) BlockAutoStartCheck.IsChecked = !block;
        state.Settings.BlockGameLoopAutoStart = ok && block;
        state.Store.Save("settings.json", state.Settings);
        StatusText.Text = msg;
        state.NotifyStatus(isAr && !ok ? "تعذر تعديل إقلاع GameLoop التلقائي." : msg);
    }

    private void OnBrowsePath(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Select GameLoop installation folder" };
        if (dlg.ShowDialog() == true) PathBox.Text = dlg.FolderName;
    }

    private void OnRefreshDetect(object sender, RoutedEventArgs e)
    {
        var raw = PathBox.Text?.Trim();
        var usable = string.IsNullOrWhiteSpace(raw) || GameLoopDetector.IsUsableOverride(raw);
        App.State.Settings.GameLoopInstallPathOverride = usable && !string.IsNullOrWhiteSpace(raw) ? raw : null;
        App.State.RefreshInstallInfo();
        PathBox.Text = App.State.Settings.GameLoopInstallPathOverride ?? App.State.InstallInfo.RootPath ?? string.Empty;
        StatusText.Text = App.State.InstallInfo.Detected
            ? $"Detected: {App.State.InstallInfo.RootPath}"
            : "GameLoop not detected (preview mode active).";
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        var state = App.State;
        state.Settings.Language = (LangCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "en";
        state.Settings.AutoBackupBeforeApply = AutoBackupCheck.IsChecked == true;
        state.Settings.MinimizeToTrayOnClose = TrayOnCloseCheck.IsChecked == true;
        state.Settings.ObsFriendlyMode = ObsModeCheck.IsChecked == true;
        state.Settings.DiscordFriendlyMode = DiscordModeCheck.IsChecked == true;
        state.Settings.ChromeFriendlyMode = ChromeModeCheck.IsChecked == true;
        state.Settings.BlockGameLoopAutoStart = BlockAutoStartCheck.IsChecked == true;
        state.Settings.DesktopShortcutsEnabled = ShortcutsCheck.IsChecked == true;
        state.Settings.MusicPlaybackEnabled = state.Music.IsEnabled;
        state.Settings.MusicVolume = state.Music.Volume;
        var rawPath = PathBox.Text?.Trim();
        var usablePath = !string.IsNullOrWhiteSpace(rawPath) && GameLoopDetector.IsUsableOverride(rawPath);
        state.Settings.GameLoopInstallPathOverride = usablePath ? rawPath : null;
        state.SaveSettings();
        PathBox.Text = state.Settings.GameLoopInstallPathOverride ?? state.InstallInfo.RootPath ?? string.Empty;
        StatusText.Text = state.L.IsRtl ? "تم حفظ جميع الإعدادات بنجاح." : "All settings saved cleanly.";
    }

    private async void OnCheckUpdatesClick(object sender, RoutedEventArgs e)
    {
        var state = App.State;
        var isAr = state.L.IsRtl;
        CheckUpdateBtn.IsEnabled = false;
        UpdateStatusText.Text = isAr ? "جارٍ التحقق من GitHub Releases..." : "Checking GitHub Releases...";
        var current = UpdateService.NormalizeVersion(typeof(App).Assembly.GetName().Version ?? new Version(3, 1, 2));
        var result = await UpdateService.CheckForUpdateAsync(current);
        if (!result.Success)
        {
            UpdateStatusText.Text = isAr
                ? "تعذر التحقق من التحديثات: " + result.Error
                : "Could not check for updates: " + result.Error;
            CheckUpdateBtn.IsEnabled = true;
            return;
        }
        if (!result.UpdateAvailable || result.Release == null)
        {
            UpdateStatusText.Text = isAr
                ? $"أنت تستخدم أحدث إصدار ({result.CurrentVersionText})."
                : $"You are running the latest version ({result.CurrentVersionText}).";
            CheckUpdateBtn.IsEnabled = true;
            return;
        }

        UpdateStatusText.Text = isAr
            ? $"الإصدار {result.LatestVersionText} متوفر — سيتم فتح نافذة التحديث الإجبارية."
            : $"Version {result.LatestVersionText} is available — opening the mandatory update window.";
        try
        {
            var win = new UpdateWindow(result.Release)
            {
                Owner = Window.GetWindow(this),
                WindowStartupLocation = WindowStartupLocation.CenterOwner
            };
            win.ShowDialog();
        }
        catch (Exception ex)
        {
            UpdateStatusText.Text = isAr ? "تعذر فتح نافذة التحديث: " + ex.Message : "Could not open the update window: " + ex.Message;
            CheckUpdateBtn.IsEnabled = true;
            return;
        }
        Application.Current.Shutdown(0);
    }

    private void OnOpenData(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", App.State.Store.BaseDirectory) { UseShellExecute = true }); }
        catch { }
    }
}
