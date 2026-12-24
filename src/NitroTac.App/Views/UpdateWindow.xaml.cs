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
    private readonly Version _currentVersion;
    private bool _allowClose;
    private bool _busy;
    private CancellationTokenSource? _cts;

    public bool InstallLaunched { get; private set; }

    public UpdateWindow(UpdateReleaseInfo release)
    {
        _release = release;
        _currentVersion = UpdateService.NormalizeVersion(typeof(App).Assembly.GetName().Version ?? new Version(3, 0, 1, 0));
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
        Badge3.Text = rtl ? "إصدار GitHub الرسمي" : "OFFICIAL GITHUB RELEASE";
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
        SideNote.Text = rtl
            ? "يتم تنزيل المثبت الرسمي من GitHub Releases والتحقق من بصمته SHA-256 قبل التشغيل. ستُغلق NITRO TAC وتُثبّت النسخة الجديدة ثم تُعاد تلقائياً."
            : "The official installer is downloaded from GitHub Releases and its SHA-256 is verified before it runs. NITRO TAC closes, the new version is installed, and the app relaunches automatically.";

        ReleasePageBtn.Content = rtl ? "فتح صفحة الإصدار" : "OPEN RELEASE PAGE";
        ExitBtn.Content = rtl ? "خروج من NITRO TAC" : "EXIT NITRO TAC";
        if (!_busy)
            InstallBtn.Content = rtl ? "تحميل وتثبيت التحديث" : "DOWNLOAD & INSTALL UPDATE";

        BuildMeta(rtl);
        ReleasePageBtn.IsEnabled = Uri.TryCreate(_release.HtmlUrl, UriKind.Absolute, out var uri) &&
                                   (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
        SetStatus(rtl
            ? "هذا التحديث إجباري. حمّل المثبت الرسمي وتحقق من SHA-256 ثم ثبّته للمتابعة."
            : "This update is required. Download the official installer, verify SHA-256, and install it to continue.", false);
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
        Row(rtl ? "ملف المثبت" : "INSTALLER", _release.Installer?.Name ?? (rtl ? "غير متوفر" : "Not available"));
        Row(rtl ? "الحجم" : "SIZE", _release.Installer != null ? FormatBytes(_release.Installer.Size) : "");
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
        InstallBtn.IsEnabled = false;
        ReleasePageBtn.IsEnabled = false;
        LangBtn.IsEnabled = false;
        ProgressPanel.Visibility = Visibility.Visible;
        DownloadProgress.Value = 0;
        ProgressText.Text = "0%";
        InstallBtn.Content = rtl ? "جارٍ التحميل..." : "DOWNLOADING...";
        SetStatus(rtl ? "جارٍ تنزيل المثبت الرسمي من GitHub..." : "Downloading the official installer from GitHub...", false);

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
            result = await UpdateService.DownloadInstallerAsync(_release, UpdateDirectory, progress, _cts.Token);
        }
        catch (Exception ex)
        {
            result = new UpdateDownloadResult { Error = ex.Message };
        }

        if (!result.Success)
        {
            _busy = false;
            InstallBtn.IsEnabled = true;
            LangBtn.IsEnabled = true;
            ReleasePageBtn.IsEnabled = _release.HtmlUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase);
            InstallBtn.Content = rtl ? "إعادة محاولة التحميل والتثبيت" : "RETRY DOWNLOAD & INSTALL";
            SetStatus(result.Error, true);
            return;
        }

        DownloadProgress.Value = 100;
        ProgressText.Text = "100%";
        InstallBtn.Content = rtl ? "جارٍ بدء المثبت..." : "STARTING INSTALLER...";
        SetStatus(rtl
            ? "تم التحقق من SHA-256. سيُشغّل المثبت الآن وتُغلق NITRO TAC مؤقتاً..."
            : "SHA-256 verified. The installer is starting now and NITRO TAC will close briefly...", false);

        try
        {
            LaunchInstaller(result.FilePath);
        }
        catch (Exception ex)
        {
            _busy = false;
            InstallBtn.IsEnabled = true;
            LangBtn.IsEnabled = true;
            ReleasePageBtn.IsEnabled = _release.HtmlUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase);
            InstallBtn.Content = rtl ? "إعادة المحاولة" : "RETRY";
            var cancelled = ex is Win32Exception { NativeErrorCode: 1223 };
            SetStatus(cancelled
                ? (rtl ? "تم إلغاء نافذة صلاحيات المسؤول (UAC). أعد المحاولة ووافق على UAC." : "The Windows UAC prompt was cancelled. Try again and approve UAC.")
                : (rtl ? "تعذر تشغيل المثبت: " + ex.Message : "Could not start the installer: " + ex.Message), true);
            return;
        }

        InstallLaunched = true;
        _allowClose = true;
        DialogResult = true;
        _ = Dispatcher.BeginInvoke(new Action(() => Application.Current.Shutdown(0)));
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
