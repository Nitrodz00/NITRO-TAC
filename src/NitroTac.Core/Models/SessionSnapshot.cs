namespace NitroTac.Core.Models;

public sealed class SessionSnapshot
{
    public string SnapshotId { get; set; } = Guid.NewGuid().ToString("N")[..12];
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public bool IsActive { get; set; }
    public bool Restored { get; set; }
    public DateTimeOffset? RestoredAt { get; set; }
    public string? OriginalPowerPlanGuid { get; set; }
    public int[]? OriginalMouseParams { get; set; } // [threshold1, threshold2, enhancePointerPrecision]
    public int? OriginalMouseSpeed { get; set; }
    public bool PowerPlanChanged { get; set; }
    public bool MouseChanged { get; set; }
    public bool TimerChanged { get; set; }
    public List<string> AppliedTweaks { get; set; } = [];
    public int RestoreAttempts { get; set; }
    public string? LastRestoreFailure { get; set; }
}

public sealed class BoostOptions
{
    public bool HighProcessPriority { get; set; } = true;
    public bool ApplyCpuAffinity { get; set; } = true;
    public int ReservedCoresForOs { get; set; } = 2;
    /// <summary>Explicit logical CPU mask chosen by the user. 0 = automatic mask.</summary>
    public long AffinityMaskOverride { get; set; }
    public bool SwitchToHighPerfPowerPlan { get; set; } = true;
    public bool UseUltimatePerformance { get; set; }
    public bool DisableMouseAcceleration { get; set; } = true;
    public bool ObsFriendlyMode { get; set; }
    public string PriorityLevel { get; set; } = "Above Normal";
    public int PollIntervalSeconds { get; set; } = 3;
}
