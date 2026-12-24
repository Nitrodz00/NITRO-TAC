using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using NitroTac.Core.Services;

namespace NitroTac.App.Views;

public partial class UpdateWindow : Window
{
    private static readonly string UpdateDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NITRO_TAC", "updates");

    private readonly UpdateReleaseInfo _release;
    private readonly UpdatePatchInfo? _patch;
    private readonly Version _currentVersion;
    private bool _allowClose;
    private bool _busy;
    private bool _forceFullInstaller;
    private CancellationTokenSource? _cts;

    private bool UseFullInstaller => _patch == null || _forceFullInstaller;

    public bool InstallLaunched { get; private set; }

    public UpdateWindow(UpdateReleaseInfo release)
    {
        _release = release;
        _currentVersion = AppInfo.Version;
        _patch = _release.FindPatchFor(_currentVersion);
        InitializeComponent();
        var workArea = SystemParameters.WorkArea;
        Width = Math.Min(Width, Math.Max(880, workArea.Width - 32));
        Height = Math.Min(Height, Math.Max(620, workArea.Height - 32));
        ReleaseNotesRenderer.Render(NotesHost, _release.Body);
        ApplyLanguage();
        Loaded += (_, _) => BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
        Closing += OnWindowClosing;
    }

    private void ApplyLanguage()
    {
        var rtl = App.State.L.IsRtl;
        FlowDirection = rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        Title = rtl ? "NITRO TAC — تحديث إجباري" : "NITRO TAC — Required Update";

        TitleText.Text = rtl ? "تحديث إجباري" : "UPDATE REQUIRED";
        SubTitleText.Text = rtl
            ? $"الإصدار {_release.VersionText} من NITRO TAC متوفر الآن"
            : $"NITRO TAC {_release.VersionText} is available";
        SubText.Text = rtl
            ? "يجب تثبيت أحدث إصدار لمتابعة استخدام NITRO TAC."
            : "Install the latest version to continue using NITRO TAC.";
        Badge1.Text = rtl ? "تحديث إجباري" : "MANDATORY UPDATE";
        Badge2.Text = rtl ? "تحقق SHA-256" : "SHA-256 VERIFIED";
        Badge3.Text = !UseFullInstaller
            ? (rtl ? "تحديث جزئي" : "INCREMENTAL PATCH")
            : (rtl ? "إصدار GitHub الرسمي" : "OFFICIAL GITHUB RELEASE");
        LangBtn.Content = rtl ? "English" : "العربية";
        LangBtn.ToolTip = rtl ? "التبديل إلى الإنجليزية" : "Switch to Arabic";

        SummaryTitle.Text = rtl ? "ملخص التحديث" : "Update summary";
        CurrentLabel.Text = rtl ? "الحالي" : "CURRENT";
        LatestLabel.Text = rtl ? "الجديد" : "NEW";
        CurrentVersionText.Text = UpdateService.FormatVersion(_currentVersion);
        LatestVersionText.Text = _release.VersionText;
        MandatoryTitle.Text = rtl ? "هذا التحديث إجباري" : "This update is required";
        MandatoryBody.Text = rtl
            ? "لا يمكن متابعة استخدام NITRO TAC قبل تثبيت هذا الإصدار. اضغط «تحميل وتثبيت التحديث» أدناه."
            : "You cannot continue using NITRO TAC until this version is installed. Press Download & Install Update below.";
        NotesTitle.Text = rtl ? "الجديد في هذا التحديث" : "WHAT'S NEW IN THIS UPDATE";
        SideNote.Text = !UseFullInstaller
            ? (rtl
                ? $"هذا تحديث جزئي: سيتم تنزيل الملفات المتغيرة فقط ({FormatBytes(_patch!.Asset.Size)}) من GitHub Releases والتحقق من بصمتها SHA-256. ستُغلق NITRO TAC، تُستبدل الملفات مع نسخة احتياطية تلقائية، ثم تُعاد تلقائياً. المثبت الكامل متاح أيضاً ({FormatBytes(_release.Installer?.Size ?? 0)})."
                : $"This is an incremental patch: only changed files ({FormatBytes(_patch!.Asset.Size)}) are downloaded from GitHub Releases and verified with SHA-256. NITRO TAC closes, the files are replaced with an automatic backup, and the app relaunches automatically. The full installer ({FormatBytes(_release.Installer?.Size ?? 0)}) is available too.")
            : (rtl
                ? "يتم تنزيل المثبت الرسمي الكامل من GitHub Releases والتحقق من بصمته SHA-256 قبل التشغيل. ستُغلق NITRO TAC وتُثبّت النسخة الجديدة ثم تُعاد تلقائياً."
                : "The full official installer is downloaded from GitHub Releases and its SHA-256 is verified before it runs. NITRO TAC closes, the new version is installed, and the app relaunches automatically.");

        ReleasePageBtn.Content = rtl ? "فتح صفحة الإصدار" : "OPEN RELEASE PAGE";
        ExitBtn.Content = rtl ? "خروج من NITRO TAC" : "EXIT NITRO TAC";
        if (!_busy)
            InstallBtn.Content = !UseFullInstaller
                ? (rtl ? "تحميل وتثبيت التحديث الجزئي" : "DOWNLOAD & INSTALL PATCH")
                : (rtl ? "تحميل وتثبيت التحديث الكامل" : "DOWNLOAD & INSTALL FULL UPDATE");

        BuildMeta(rtl);
        ReleasePageBtn.IsEnabled = Uri.TryCreate(_release.HtmlUrl, UriKind.Absolute, out var uri) &&
                                   (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
        SetStatus(rtl
            ? (!UseFullInstaller
                ? "هذا التحديث إجباري. حمّل التحديث الجزئي وتحقق من SHA-256 ثم ثبّته للمتابعة."
                : "هذا التحديث إجباري. حمّل المثبت الرسمي الكامل وتحقق من SHA-256 ثم ثبّته للمتابعة.")
            : (!UseFullInstaller
                ? "This update is required. Download the incremental patch, verify SHA-256, and install it to continue."
                : "This update is required. Download the full official installer, verify SHA-256, and install it to continue."), false);
    }

    private void BuildMeta(bool rtl)
    {
        MetaHost.Children.Clear();
        void Row(string label, string value)
        {
            var stack = new StackPanel { Margin = new Thickness(0, 0, 0, 7) };
            stack.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 9.6,
                FontWeight = FontWeights.SemiBold,
                Foreground = Res("TextMutedBrush")
            });
            stack.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(value) ? "—" : value,
                FontSize = 11.6,
                Foreground = Res("TextBrush"),
                TextWrapping = TextWrapping.Wrap
            });
            MetaHost.Children.Add(stack);
        }

        Row(rtl ? "رقم الإصدار" : "RELEASE", _release.TagName);
        Row(rtl ? "تاريخ النشر" : "PUBLISHED",
            _release.PublishedAt.HasValue ? _release.PublishedAt.Value.ToLocalTime().ToString("yyyy-MM-dd") : "");
        if (!UseFullInstaller)
        {
            Row(rtl ? "نوع التحديث" : "UPDATE TYPE", rtl ? "تحديث جزئي — الملفات المتغيرة فقط" : "Incremental patch — changed files only");
            Row(rtl ? "ملف التحديث" : "PACKAGE", _patch!.Asset.Name);
            Row(rtl ? "حجم التحميل" : "DOWNLOAD SIZE", FormatBytes(_patch.Asset.Size));
            Row(rtl ? "المثبت الكامل" : "FULL INSTALLER",
                _release.Installer != null ? FormatBytes(_release.Installer.Size) : (rtl ? "غير متوفر" : "Not available"));
        }
        else
        {
            Row(rtl ? "نوع التحديث" : "UPDATE TYPE", rtl ? "المثبت الكامل" : "Full installer");
            Row(rtl ? "ملف المثبت" : "PACKAGE", _release.Installer?.Name ?? (rtl ? "غير متوفر" : "Not available"));
            Row(rtl ? "حجم التحميل" : "DOWNLOAD SIZE", _release.Installer != null ? FormatBytes(_release.Installer.Size) : "");
        }
        Row(rtl ? "التحقق" : "VERIFICATION", _release.Checksums?.Name ?? "SHA256SUMS.txt");
    }

    private void OnLanguageClick(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        var state = App.State;
        var next = state.L.IsRtl ? "en" : "ar";
        if (state.Settings.Language == next)
        {
            ApplyLanguage();
            return;
        }
        state.Settings.Language = next;
        state.SaveSettings();
        ApplyLanguage();
    }

    private async void OnInstallClick(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        _busy = true;
        var rtl = App.State.L.IsRtl;
        var patch = UseFullInstaller ? null : _patch;
        InstallBtn.IsEnabled = false;
        ReleasePageBtn.IsEnabled = false;
        LangBtn.IsEnabled = false;
        ProgressPanel.Visibility = Visibility.Visible;
        DownloadProgress.Value = 0;
        ProgressText.Text = "0%";
        InstallBtn.Content = rtl ? "جارٍ التحميل..." : "DOWNLOADING...";
        SetStatus(rtl
            ? (patch != null ? "جارٍ تنزيل التحديث الجزئي من GitHub..." : "جارٍ تنزيل المثبت الرسمي من GitHub...")
            : (patch != null ? "Downloading the incremental patch from GitHub..." : "Downloading the official installer from GitHub..."), false);

        _cts?.Dispose();
        _cts = new CancellationTokenSource(TimeSpan.FromMinutes(10));
        var progress = new Progress<double>(p =>
        {
            var pct = Math.Clamp(p * 100, 0, 100);
            DownloadProgress.Value = pct;
            ProgressText.Text = $"{pct:F0}%";
        });

        UpdateDownloadResult result;
        try
        {
            result = patch != null
                ? await UpdateService.DownloadPatchAsync(_release, patch.Asset, UpdateDirectory, progress, _cts.Token)
                : await UpdateService.DownloadInstallerAsync(_release, UpdateDirectory, progress, _cts.Token);
        }
        catch (Exception ex)
        {
            result = new UpdateDownloadResult { Error = ex.Message };
        }

        if (!result.Success)
        {
            ResetAfterFailure(result.Error);
            return;
        }

        DownloadProgress.Value = 100;
        ProgressText.Text = "100%";
        InstallBtn.Content = rtl
            ? (patch != null ? "جارٍ تجهيز التحديث الجزئي..." : "جارٍ بدء المثبت...")
            : (patch != null ? "PREPARING PATCH..." : "STARTING INSTALLER...");
        SetStatus(rtl
            ? (patch != null
                ? "تم التحقق من SHA-256. سيُطبَّق التحديث الجزئي الآن وتُغلق NITRO TAC مؤقتاً..."
                : "تم التحقق من SHA-256. سيُشغّل المثبت الآن وتُغلق NITRO TAC مؤقتاً...")
            : (patch != null
                ? "SHA-256 verified. The incremental patch will be applied now and NITRO TAC will close briefly..."
                : "SHA-256 verified. The installer is starting now and NITRO TAC will close briefly..."), false);

        try
        {
            if (patch != null)
            {
                var patchRoot = Path.Combine(UpdateDirectory, $"patch-{_release.VersionText}");
                var staging = Path.Combine(patchRoot, "staging");
                if (!DeltaUpdateService.TryPreparePatch(result.FilePath, staging, _currentVersion, _release.Version, out var prepared, out var prepError) ||
                    prepared == null)
                {
                    if (_release.Installer == null)
                    {
                        ResetAfterFailure(prepError);
                        return;
                    }
                    _forceFullInstaller = true;
                    ApplyLanguage();
                    DownloadProgress.Value = 0;
                    ProgressText.Text = "0%";
                    InstallBtn.Content = rtl ? "جارٍ تنزيل المثبت الكامل..." : "DOWNLOADING FULL INSTALLER...";
                    SetStatus(rtl
                        ? $"فشل التحقق من التحديث الجزئي: {prepError} سيتم استخدام المثبت الكامل بدلاً منه."
                        : $"Patch validation failed: {prepError} Using the full installer instead.", true);

                    UpdateDownloadResult fullResult;
                    try
                    {
                        fullResult = await UpdateService.DownloadInstallerAsync(_release, UpdateDirectory, progress, _cts.Token);
                    }
                    catch (Exception ex)
                    {
                        fullResult = new UpdateDownloadResult { Error = ex.Message };
                    }
                    if (!fullResult.Success)
                    {
                        ResetAfterFailure(fullResult.Error);
                        return;
                    }
                    DownloadProgress.Value = 100;
                    ProgressText.Text = "100%";
                    InstallBtn.Content = rtl ? "جارٍ بدء المثبت..." : "STARTING INSTALLER...";
                    SetStatus(rtl
                        ? "تم التحقق من SHA-256. سيُشغّل المثبت الكامل الآن وتُغلق NITRO TAC مؤقتاً..."
                        : "SHA-256 verified. The full installer is starting now and NITRO TAC will close briefly...", false);
                    LaunchInstaller(fullResult.FilePath);
                }
                else
                {
                    var logPath = Path.Combine(UpdateDirectory, "patch-apply.log");
                    var scriptPath = Path.Combine(patchRoot, "apply-patch.ps1");
                    Directory.CreateDirectory(patchRoot);
                    File.WriteAllText(scriptPath,
                        DeltaUpdateService.BuildApplyScript(prepared, AppContext.BaseDirectory, Environment.ProcessId, logPath),
                        new System.Text.UTF8Encoding(false));
                    LaunchPatchApply(scriptPath);
                }
            }
            else
            {
                LaunchInstaller(result.FilePath);
            }
        }
        catch (Exception ex)
        {
            var cancelled = ex is Win32Exception { NativeErrorCode: 1223 };
            ResetAfterFailure(cancelled
                ? (rtl ? "تم إلغاء نافذة صلاحيات المسؤول (UAC). أعد المحاولة ووافق على UAC." : "The Windows UAC prompt was cancelled. Try again and approve UAC.")
                : (rtl ? "تعذر بدء التحديث: " + ex.Message : "Could not start the update: " + ex.Message));
            return;
        }

        InstallLaunched = true;
        _allowClose = true;
        DialogResult = true;
        _ = Dispatcher.BeginInvoke(new Action(() => Application.Current.Shutdown(0)));
    }

    private void ResetAfterFailure(string message)
    {
        _busy = false;
        var rtl = App.State.L.IsRtl;
        InstallBtn.IsEnabled = true;
        LangBtn.IsEnabled = true;
        ReleasePageBtn.IsEnabled = _release.HtmlUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase);
        InstallBtn.Content = !UseFullInstaller
            ? (rtl ? "إعادة محاولة تحميل التحديث الجزئي" : "RETRY PATCH DOWNLOAD & INSTALL")
            : (rtl ? "إعادة محاولة التحميل والتثبيت" : "RETRY DOWNLOAD & INSTALL");
        SetStatus(message, true);
    }

    private static void LaunchPatchApply(string scriptPath)
    {
        var powershell = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.System),
            "WindowsPowerShell", "v1.0", "powershell.exe");
        if (!File.Exists(powershell)) powershell = "powershell.exe";
        Process.Start(new ProcessStartInfo(powershell)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = UpdateDirectory,
            Arguments = $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{scriptPath}\""
        });
    }

    private static void LaunchInstaller(string installerPath)
    {
        Directory.CreateDirectory(UpdateDirectory);
        var appDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var installed = File.Exists(Path.Combine(appDir, "unins000.exe"));
        var args = "/SILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /FORCECLOSEAPPLICATIONS";
        if (installed)
            args += $" /DIR=\"{appDir}\"";
        var logPath = Path.Combine(UpdateDirectory, "install.log");
        args += $" /LOG=\"{logPath}\"";
        Process.Start(new ProcessStartInfo(installerPath)
        {
            UseShellExecute = true,
            Verb = "runas",
            Arguments = args,
            WorkingDirectory = Path.GetDirectoryName(installerPath) ?? UpdateDirectory
        });
    }

    private void OnOpenReleasePage(object sender, RoutedEventArgs e)
    {
        if (!Uri.TryCreate(_release.HtmlUrl, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            return;
        try
        {
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, true);
        }
    }

    private void OnExitClick(object sender, RoutedEventArgs e)
    {
        _cts?.Cancel();
        _allowClose = true;
        DialogResult = false;
        _ = Dispatcher.BeginInvoke(new Action(() => Application.Current.Shutdown(0)));
    }

    private void SetStatus(string text, bool isError)
    {
        StatusText.Text = text;
        StatusText.Foreground = Res(isError ? "DangerBrush" : "TextMutedBrush");
    }

    private Brush Res(string key) => (Brush)FindResource(key);

    private static string FormatBytes(long bytes)
    {
        if (bytes <= 0) return "—";
        var mb = bytes / (1024.0 * 1024.0);
        return mb >= 1 ? $"{mb:F1} MB" : $"{bytes / 1024.0:F0} KB";
    }

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (_allowClose) return;
        e.Cancel = true;
    }

    private void OnHeaderMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;
        try { DragMove(); }
        catch { }
    }
}
