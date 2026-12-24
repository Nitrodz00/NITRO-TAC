using System.Windows;
using System.Windows.Controls;
using NitroTac.Core.Models;
using NitroTac.Core.Services;

namespace NitroTac.App.Views;

public partial class HomeView : UserControl
{
    private readonly MainWindow _window;
    private readonly DisplayProfile _recommended;

    public HomeView(MainWindow window)
    {
        InitializeComponent();
        _window = window;

        var state = App.State;
        var L = state.L;
        var (_, totalRamGb, _) = HardwareTelemetryService.ReadMemory();
        _recommended = PresetCatalog.RecommendDisplayProfile(totalRamGb, Environment.ProcessorCount);

        TitleText.Text = L["Home.Title"];
        DescText.Text = L["Home.Desc"];
        HeroBrandSub.Text = L["Home.HeroSub"];
        CpuLabel.Text = L["Home.Cpu"];
        RamLabel.Text = L["Home.Ram"];
        GlLabel.Text = L["Home.GameLoop"];
        GuardLabel.Text = L["Home.Guard"];
        TempNote.Text = L["Home.TempNote"];
        ChartTitle.Text = L["Home.TelemetryChart"];
        RecTitle.Text = L["Home.Recommended"];
        ApplyRecBtn.Content = L["Home.ApplyRecommended"];
        LaunchTitle.Text = L["Home.QuickLaunch"];

        RecProfileName.Text = _recommended.Name;
        RecProfileDetails.Text = $"{_recommended.Width}x{_recommended.Height} · {_recommended.MatchFps} FPS · {_recommended.RenderApi} · {Environment.ProcessorCount} CPU threads · {totalRamGb:F1} GB RAM";

        LaunchList.ItemsSource = PresetCatalog.GameTargets;
        RenderSnapshot(state.LatestSample);

        state.TelemetryUpdated += OnTelemetry;
        Unloaded += (_, _) => state.TelemetryUpdated -= OnTelemetry;
    }

    private void OnTelemetry(TelemetrySample sample) => Dispatcher.Invoke(() =>
    {
        if (IsLoaded) RenderSnapshot(sample);
    });

    private void RenderSnapshot(TelemetrySample? sample)
    {
        var state = App.State;
        var L = state.L;

        if (sample != null)
        {
            CpuValue.Text = $"{sample.CpuPercent:F0}%";
            CpuBar.Value = sample.CpuPercent;
            RamValue.Text = $"{sample.RamUsedGb:F1} GB";
            RamBar.Value = sample.RamUsedPercent;
        }

        GlValue.Text = state.InstallInfo.Detected ? L["Home.Detected"] : L["Home.NotDetected"];
        GlDetail.Text = state.InstallInfo.DetectionSource;
        GuardValue.Text = state.SessionGuard.IsRunning ? L["Home.Active"] : L["Home.Idle"];

        LiveChart.Values = state.CpuHistory.ToArray();
        LiveChart.SecondaryValues = state.RamHistory.ToArray();
    }

    private async void OnApplyRecommended(object sender, RoutedEventArgs e)
    {
        var state = App.State;
        var L = state.L;
        ApplyRecBtn.IsEnabled = false;
        try
        {
            var importKeymap = state.Settings.IncludeKeymapOnApply &&
                               Core.Services.GameLoopKeymapImportService.FindReadyKeymapFile() != null;
            var flow = await state.ApplyDisplayProfileAsync(_recommended, restartIfRunning: true, importKeymap: importKeymap);
            var summary = flow.ApplyResult.Message;
            if (flow.LaunchMessage.Length > 0) summary += " " + flow.LaunchMessage;
            if (flow.LogCheck.Length > 0) summary += " " + flow.LogCheck;
            state.NotifyStatus(summary);
            if (!flow.ApplyResult.Success)
                NitroDialog.ShowInfo(summary, "NITRO TAC", Window.GetWindow(this));
        }
        finally
        {
            ApplyRecBtn.IsEnabled = true;
        }
        _window.Navigate("display");
    }

    private void OnLaunchGame(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: GameLaunchTarget target })
        {
            var ok = App.State.TryLaunchGame(target, out var msg);
            App.State.NotifyStatus(msg);
            if (!ok)
                NitroDialog.ShowInfo(msg, "NITRO TAC");
        }
    }
}
