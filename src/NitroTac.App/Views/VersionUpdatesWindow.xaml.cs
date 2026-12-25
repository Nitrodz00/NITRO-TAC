using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using NitroTac.Core.Services;

namespace NitroTac.App.Views;

public sealed class VersionListItem : INotifyPropertyChanged
{
    public VersionReleaseEntry Release { get; init; } = null!;
    public string Version => Release.Version;
    public string DateText => Release.PublishedAt?.ToLocalTime().ToString("yyyy-MM-dd") ??
        (App.State.L.IsRtl ? "تاريخ الإصدار غير متوفر" : "Release date unavailable");
    public string StatusText => Release.IsCurrent
        ? (App.State.L.IsRtl ? "الحالي" : "CURRENT")
        : Release.IsLatest
            ? (App.State.L.IsRtl ? "الأحدث" : "LATEST")
            : (App.State.L.IsRtl ? "قديم" : "OLDER");
    public bool IsCurrent => Release.IsCurrent;
    public bool IsSelected { get => _isSelected; set { _isSelected = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected))); } }
    private bool _isSelected;
    public event PropertyChangedEventHandler? PropertyChanged;
}

public partial class VersionUpdatesWindow : Window
{
    private IReadOnlyList<VersionReleaseEntry> _releases = [];

    public VersionUpdatesWindow()
    {
        InitializeComponent();
        ApplyLanguage();
        Loaded += async (_, _) => await LoadReleasesAsync();
    }

    private async Task LoadReleasesAsync()
    {
        LoadingText.Text = App.State.L.IsRtl
            ? "جارٍ تحميل سجل GitHub Releases..."
            : "Loading GitHub Releases...";
        try
        {
            _releases = await VersionUpdatesService.LoadAsync(AppInfo.Version);
            var items = _releases.Select(r => new VersionListItem { Release = r }).ToList();
            VersionsList.ItemsSource = items;
            LoadingText.Visibility = Visibility.Collapsed;
            if (items.Count == 0)
            {
                LoadingText.Visibility = Visibility.Visible;
                LoadingText.Text = App.State.L.IsRtl
                    ? "لا تتوفر بيانات إصدارات موثقة من GitHub."
                    : "No documented release data is available from GitHub.";
                return;
            }
            VersionsList.SelectedIndex = 0;
        }
        catch (Exception ex)
        {
            LoadingText.Text = App.State.L.IsRtl
                ? $"تعذر تحميل الإصدارات: {ex.Message}"
                : $"Could not load releases: {ex.Message}";
        }
    }

    private void OnVersionSelected(object sender, SelectionChangedEventArgs e)
    {
        foreach (var previous in e.RemovedItems.OfType<VersionListItem>())
            previous.IsSelected = false;
        foreach (var current in e.AddedItems.OfType<VersionListItem>())
            current.IsSelected = true;

        if (VersionsList.SelectedItem is not VersionListItem item) return;
        ShowRelease(item.Release);
    }

    private void ShowRelease(VersionReleaseEntry release)
    {
        var rtl = App.State.L.IsRtl;
        var details = VersionUpdatesService.ParseDetails(release.Body, rtl);
        var summary = VersionUpdatesService.ExtractSummary(release.Body, rtl);
        SelectedVersionText.Text = $"NITRO TAC {release.Version}";
        SelectedDateText.Text = release.PublishedAt.HasValue
            ? (rtl
                ? $"تاريخ الإصدار: {release.PublishedAt.Value.ToLocalTime():yyyy-MM-dd}"
                : $"Release date: {release.PublishedAt.Value.ToLocalTime():yyyy-MM-dd}")
            : (rtl ? "تاريخ الإصدار غير متوفر في بيانات GitHub." : "Release date is unavailable in GitHub data.");
        SelectedSummaryCard.Visibility = string.IsNullOrWhiteSpace(summary) ? Visibility.Collapsed : Visibility.Visible;
        SelectedSummaryText.Text = summary;

        CurrentBadge.Visibility = release.IsCurrent ? Visibility.Visible : Visibility.Collapsed;
        CurrentBadgeText.Text = rtl ? "الإصدار الحالي" : "CURRENT VERSION";

        SetItems(NewFeaturesCard, NewFeaturesList, details.NewFeatures);
        SetItems(ImprovementsCard, ImprovementsList, details.Improvements);
        SetItems(BugFixesCard, BugFixesList, details.BugFixes);
        SetItems(SecurityCard, SecurityList, details.Security);
        SetItems(PerformanceCard, PerformanceList, details.Performance);

        var total = details.NewFeatures.Count + details.Improvements.Count + details.BugFixes.Count +
                    details.Security.Count + details.Performance.Count;
        MissingDetailsText.Text = total == 0
            ? (rtl
                ? "لا تتوفر تفاصيل مجزأة موثقة لهذا الإصدار في قسم Release Notes المنشور."
                : "No documented category details are available for this release in the published Release Notes.")
            : string.Empty;
    }

    private static void SetItems(Border card, ItemsControl control, IReadOnlyList<string> items)
    {
        card.Visibility = items.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        control.ItemsSource = items;
    }

    private void ApplyLanguage()
    {
        var rtl = App.State.L.IsRtl;
        FlowDirection = rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        CurrentBadge.HorizontalAlignment = rtl ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        Title = rtl ? "NITRO TAC — تحديثات الإصدارات" : "NITRO TAC — VERSION UPDATES";
        TitleText.Text = rtl ? "تحديثات الإصدارات" : "VERSION UPDATES";
        SubText.Text = rtl
            ? "سجل الإصدارات وتفاصيل التحديثات الموثقة"
            : "Release history and verified update details";
        HistoryTitle.Text = rtl ? "سجل الإصدارات" : "VERSION HISTORY";
        NewFeaturesTitle.Text = rtl ? "ميزات جديدة" : "NEW FEATURES";
        ImprovementsTitle.Text = rtl ? "تحسينات" : "IMPROVEMENTS";
        BugFixesTitle.Text = rtl ? "إصلاحات الأخطاء" : "BUG FIXES";
        SecurityTitle.Text = rtl ? "الأمان" : "SECURITY";
        PerformanceTitle.Text = rtl ? "الأداء" : "PERFORMANCE";
        LangBtn.Content = rtl ? "English" : "العربية";
    }

    private void OnLanguageClick(object sender, RoutedEventArgs e)
    {
        var next = App.State.L.IsRtl ? "en" : "ar";
        App.State.Settings.Language = next;
        App.State.SaveSettings();
        ApplyLanguage();
        if (_releases.Count > 0)
        {
            var selectedTag = (VersionsList.SelectedItem as VersionListItem)?.Release.Tag;
            var items = _releases.Select(r => new VersionListItem { Release = r }).ToList();
            VersionsList.ItemsSource = items;
            VersionsList.SelectedItem = items.FirstOrDefault(item => item.Release.Tag == selectedTag) ?? items[0];
        }
    }

    private void OnHeaderMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left) DragMove();
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}
