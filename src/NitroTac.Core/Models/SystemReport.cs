namespace NitroTac.Core.Models;

public enum CheckStatus
{
    Pass = 0,
    Warn = 1,
    Fail = 2
}

public sealed class HealthCheckItem
{
    public string Id { get; set; } = string.Empty;
    public string TitleKey { get; set; } = string.Empty;
    public string FallbackTitle { get; set; } = string.Empty;
    public CheckStatus Status { get; set; } = CheckStatus.Pass;
    public string Detail { get; set; } = string.Empty;
    public string Recommendation { get; set; } = string.Empty;
    public int Weight { get; set; } = 1;
}

public sealed class SystemReport
{
    public DateTimeOffset Timestamp { get; set; } = DateTimeOffset.UtcNow;
    public string OsVersion { get; set; } = string.Empty;
    public bool Is64BitOs { get; set; }
    public string CpuName { get; set; } = "Unknown CPU";
    public int LogicalCores { get; set; }
    public double RamTotalGb { get; set; }
    public double RamAvailableGb { get; set; }
    public string GpuName { get; set; } = "Unknown GPU";
    public string GpuDriver { get; set; } = "N/A";
    public double DiskFreeGb { get; set; }
    public string ActivePowerPlan { get; set; } = "Unknown";
    public bool GameLoopDetected { get; set; }
    public string? GameLoopPath { get; set; }
    public bool MouseAccelerationEnabled { get; set; }
    public int ReadinessScore { get; set; }
    public List<HealthCheckItem> Checks { get; set; } = [];
}
