using System.Diagnostics;
using System.Net.NetworkInformation;

namespace NitroTac.Core.Services;

public sealed record PingResultItem(string Name, string Host, long? RoundtripMs, string Status);

public sealed class NetworkOptimizerService
{
    public static readonly (string Name, string Host)[] DefaultTargets =
    [
        ("Cloudflare DNS", "1.1.1.1"),
        ("Google DNS", "8.8.8.8"),
        ("Quad9 DNS", "9.9.9.9"),
        ("OpenDNS", "208.67.222.222")
    ];

    public async Task<IReadOnlyList<PingResultItem>> RunLatencyTestAsync(CancellationToken ct = default)
    {
        var results = new List<PingResultItem>();
        foreach (var (name, host) in DefaultTargets)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                using var ping = new Ping();
                var reply = await ping.SendPingAsync(host, 2000);
                if (reply.Status == IPStatus.Success)
                    results.Add(new PingResultItem(name, host, reply.RoundtripTime, $"{reply.RoundtripTime} ms"));
                else
                    results.Add(new PingResultItem(name, host, null, reply.Status.ToString()));
            }
            catch (Exception ex)
            {
                results.Add(new PingResultItem(name, host, null, $"Error: {ex.Message}"));
            }
        }
        return results;
    }

    public static (bool Success, string Output) FlushDnsCache()
    {
        var res = ProcessRunner.Run("ipconfig.exe", "/flushdns", 5000);
        if (res.TimedOut)
            return (false, "ipconfig /flushdns timed out.");
        var output = res.Combined;
        return (res.ExitCode == 0, string.IsNullOrWhiteSpace(output) ? "DNS resolver cache flushed." : output);
    }

    public static string GetActiveAdapterSummary()
    {
        try
        {
            var adapter = NetworkInterface.GetAllNetworkInterfaces()
                .FirstOrDefault(n =>
                    n.OperationalStatus == OperationalStatus.Up &&
                    n.NetworkInterfaceType != NetworkInterfaceType.Loopback &&
                    n.NetworkInterfaceType != NetworkInterfaceType.Tunnel);

            if (adapter == null)
                return "No active network adapter detected.";

            var props = adapter.GetIPProperties();
            var dns = props.DnsAddresses.Select(d => d.ToString()).Take(3);
            var dnsStr = string.Join(", ", dns);
            var speedMbps = adapter.Speed > 0 ? $"{adapter.Speed / 1_000_000} Mbps" : "N/A";
            return $"{adapter.Name} ({adapter.NetworkInterfaceType}) · {speedMbps} · DNS: {(string.IsNullOrEmpty(dnsStr) ? "Auto" : dnsStr)}";
        }
        catch (Exception ex)
        {
            return $"Unable to read adapter info: {ex.Message}";
        }
    }
}
