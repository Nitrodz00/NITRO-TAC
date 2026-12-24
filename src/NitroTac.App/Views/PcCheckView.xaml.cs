using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using NitroTac.Core.Models;
using NitroTac.Core.Services;

namespace NitroTac.App.Views;

public partial class PcCheckView : UserControl
{
    private SystemReport? _report;

    public PcCheckView()
    {
        InitializeComponent();
        var L = App.State.L;
        TitleText.Text = L["Check.Title"];
        DescText.Text = L["Check.Desc"];
        RefreshBtn.Content = L["Check.RunScan"];
        ExportBtn.Content = L["Check.Export"];
        FastTitle.Text = L["Check.FastTitle"];
        FastDesc.Text = L["Check.FastDesc"];
        FastBtn.Content = L["Check.FastBtn"];
        StableTitle.Text = L["Check.StableTitle"];
        StableBtn.Content = L["Check.StableBtn"];
        WinChecksTitle.Text = L["Check.WinChecks"];
        _ = RunScanAsync();
    }

    private async Task RunScanAsync()
    {
        RefreshBtn.IsEnabled = false;
        ScoreValue.Text = "…";
        try
        {
            _report = await Task.Run(() => App.State.PcCheck.RunFullScan(App.State.InstallInfo));
            ApplyReport(_report);
        }
        catch (Exception ex)
        {
            HeadlineText.Text = ex.Message;
        }
        finally
        {
            RefreshBtn.IsEnabled = true;
        }
    }

    private void ApplyReport(SystemReport report)
    {
        ScoreValue.Text = $"{report.ReadinessScore}";
        HeadlineText.Text = report.ReadinessScore >= 85 ? "Ready for smooth high-FPS play" : "Review recommendations below";
        SummaryText.Text = $"{report.CpuName} · {report.LogicalCores} logical CPUs · {report.RamTotalGb:F1} GB RAM · {report.GpuName}";

        var vbsCheck = report.Checks.FirstOrDefault(c => c.Id == "vbs");
        var vbsOn = vbsCheck?.Detail.EndsWith("On", StringComparison.OrdinalIgnoreCase) == true;
        EngineModeText.Text = vbsOn
            ? "Windows virtualization / VBS is active — GameLoop uses Hyper-V compatibility mode."
            : "Virtualization overhead looks low — ideal for Fast native mode.";
        var accent = (System.Windows.Media.Brush)FindResource("AccentBrush");
        var normal = (System.Windows.Media.Brush)FindResource("BorderBrush");
        FastModeCard.BorderBrush = vbsOn ? normal : accent;
        StableModeCard.BorderBrush = vbsOn ? accent : normal;

        ChecksList.ItemsSource = report.Checks;
    }

    private async void OnRunScan(object sender, RoutedEventArgs e)
    {
        await RunScanAsync();
        App.State.NotifyStatus($"PC Check complete — score {_report?.ReadinessScore}/100.");
    }

    private void OnOpenFeatures(object sender, RoutedEventArgs e) =>
        SystemIntegrationService.OpenWindowsUri("optionalfeatures.exe");

    private void OnOpenCoreIsolation(object sender, RoutedEventArgs e) =>
        SystemIntegrationService.OpenWindowsUri("windowsdefender://coreisolation/");

    private void OnExport(object sender, RoutedEventArgs e)
    {
        if (_report == null) return;
        var dlg = new SaveFileDialog
        {
            Filter = "Text Report (*.txt)|*.txt|JSON Report (*.json)|*.json",
            FileName = $"nitro-tac-pccheck-{DateTime.Now:yyyyMMdd}.txt"
        };
        if (dlg.ShowDialog() != true) return;
        try
        {
            if (dlg.FileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                File.WriteAllText(dlg.FileName, App.State.Store.Serialize(_report));
            else
                File.WriteAllText(dlg.FileName, PcCheckService.FormatReportText(_report));
            App.State.NotifyStatus($"Report exported to {dlg.FileName}");
        }
        catch (Exception ex)
        {
            App.State.NotifyStatus($"Export failed: {ex.Message}");
        }
    }
}
