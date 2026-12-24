namespace NitroTac.Core.Models;

public sealed class TelemetrySample
{
    public DateTimeOffset Timestamp { get; set; } = DateTimeOffset.UtcNow;
    public double CpuPercent { get; set; }
    public double RamUsedPercent { get; set; }
    public double RamUsedGb { get; set; }
    public double RamTotalGb { get; set; }
    public double GpuPercent { get; set; }
    public double? TemperatureC { get; set; }
    public int? GameLoopProcessCount { get; set; }
    public double? GameLoopRamMb { get; set; }
    public TimeSpan Uptime { get; set; }
}
