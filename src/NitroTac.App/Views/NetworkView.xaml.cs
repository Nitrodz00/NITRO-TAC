using System.Windows;
using System.Windows.Controls;
using NitroTac.Core.Services;

namespace NitroTac.App.Views;

public partial class NetworkView : UserControl
{
    private readonly NetworkOptimizerService _net = new();

    public NetworkView()
    {
        InitializeComponent();
        var L = App.State.L;
        TitleText.Text = L["Net.Title"];
        DescText.Text = L["Net.Desc"];
        AdapterLabel.Text = L["Net.AdapterLabel"];
        PingBtn.Content = L["Net.PingBtn"];
        FlushBtn.Content = L["Net.FlushBtn"];
        WinNetBtn.Content = L["Net.WinNetBtn"];
        ResultsTitle.Text = L["Net.ResultsTitle"];
        AdapterText.Text = NetworkOptimizerService.GetActiveAdapterSummary();
    }

    private async void OnPingTest(object sender, RoutedEventArgs e)
    {
        PingBtn.IsEnabled = false;
        StatusText.Text = "Measuring latency across DNS & edge nodes...";
        try
        {
            var results = await _net.RunLatencyTestAsync();
            PingList.ItemsSource = results;
            var best = results.Where(r => r.RoundtripMs.HasValue).OrderBy(r => r.RoundtripMs).FirstOrDefault();
            StatusText.Text = best != null
                ? $"Completed. Lowest latency: {best.Name} ({best.Host}) at {best.RoundtripMs} ms."
                : "Latency test finished — no reachable responses.";
            App.State.NotifyStatus(StatusText.Text);
        }
        finally
        {
            PingBtn.IsEnabled = true;
        }
    }

    private async void OnFlushDns(object sender, RoutedEventArgs e)
    {
        FlushBtn.IsEnabled = false;
        try
        {
            var (ok, output) = await Task.Run(() => NetworkOptimizerService.FlushDnsCache());
            StatusText.Text = ok ? $"DNS cache flushed: {output}" : $"Flush DNS failed: {output}";
            App.State.NotifyStatus(ok ? "DNS cache flushed." : "DNS flush failed.");
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Flush DNS failed: {ex.Message}";
        }
        finally
        {
            FlushBtn.IsEnabled = true;
        }
    }

    private void OnOpenNetSettings(object sender, RoutedEventArgs e)
    {
        SystemIntegrationService.OpenWindowsUri("ms-settings:network-status");
    }
}
