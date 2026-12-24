using System.Text;
using NitroTac.Core.Models;

namespace NitroTac.Core.Services;

public sealed class PcCheckService
{
    public SystemReport RunFullScan(GameLoopInstallInfo install)
    {
        var (_, totalRamGb, usedPct) = HardwareTelemetryService.ReadMemory();
        var availRamGb = Math.Max(0, totalRamGb * (1.0 - usedPct / 100.0));
        var cpuName = HardwareTelemetryService.ReadCpuName();
        var (gpuName, gpuDriver) = HardwareTelemetryService.ReadPrimaryGpuInfo();
        var (powerPlanGuid, powerPlanName) = BoostLabService.GetActivePowerPlan();
        var (_, _, mouseAccel) = MouseAndKeymapService.ReadWindowsMouseState();
        var (monW, monH, monHz) = SystemIntegrationService.GetMonitorDisplayMode();

        var hvci = SystemIntegrationService.ReadRegistryDwordFlag(
            @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled");
        var vbs = SystemIntegrationService.ReadRegistryDwordFlag(
            @"SYSTEM\CurrentControlSet\Control\DeviceGuard", "EnableVirtualizationBasedSecurity");
        var gpuPrefCount = SystemIntegrationService.CountHighPerfGpuPreferences();
        var fwPublic = SystemIntegrationService.CheckFirewallPublicEnabled();

        var sysDrive = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\");
        var freeDiskGb = sysDrive.IsReady ? sysDrive.AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0) : 0;

        var report = new SystemReport
        {
            Timestamp = DateTimeOffset.UtcNow,
            OsVersion = Environment.OSVersion.VersionString,
            Is64BitOs = Environment.Is64BitOperatingSystem,
            CpuName = cpuName,
            LogicalCores = Environment.ProcessorCount,
            RamTotalGb = Math.Round(totalRamGb, 1),
            RamAvailableGb = Math.Round(availRamGb, 1),
            GpuName = gpuName,
            GpuDriver = gpuDriver,
            DiskFreeGb = Math.Round(freeDiskGb, 1),
            ActivePowerPlan = powerPlanName,
            GameLoopDetected = install.Detected,
            GameLoopPath = install.RootPath,
            MouseAccelerationEnabled = mouseAccel
        };

        var checks = report.Checks;

        checks.Add(new HealthCheckItem
        {
            Id = "monitor-hz",
            FallbackTitle = "Monitor Refresh Rate",
            Status = monHz >= 120 ? CheckStatus.Pass : (monHz >= 75 ? CheckStatus.Pass : CheckStatus.Warn),
            Detail = $"{monW} × {monH} · up to {monHz} Hz",
            Recommendation = monHz >= 120 ? "Ready for 120 FPS gameplay." : "Ensure Windows Display uses your monitor's highest Hz."
        });

        checks.Add(new HealthCheckItem
        {
            Id = "os-64bit",
            FallbackTitle = "Windows Build & Architecture",
            Status = report.Is64BitOs ? CheckStatus.Pass : CheckStatus.Fail,
            Detail = $"{report.OsVersion} ({(report.Is64BitOs ? "64-bit" : "32-bit")})",
            Recommendation = report.Is64BitOs ? "Standard 64-bit Windows supported." : "Upgrade to 64-bit Windows 10/11."
        });

        checks.Add(new HealthCheckItem
        {
            Id = "cpu-cores",
            FallbackTitle = "CPU Logical Cores",
            Status = report.LogicalCores >= 8 ? CheckStatus.Pass : (report.LogicalCores >= 4 ? CheckStatus.Warn : CheckStatus.Fail),
            Detail = $"{report.CpuName} ({report.LogicalCores} threads)",
            Recommendation = report.LogicalCores >= 8 ? "Plenty of headroom for OS + GameLoop." : "Reserve at least 2 threads for Windows."
        });

        checks.Add(new HealthCheckItem
        {
            Id = "ram-total",
            FallbackTitle = "System Memory (RAM)",
            Status = report.RamTotalGb >= 15.5 ? CheckStatus.Pass : (report.RamTotalGb >= 7.5 ? CheckStatus.Warn : CheckStatus.Fail),
            Detail = $"{report.RamTotalGb:F1} GB total ({report.RamAvailableGb:F1} GB available)",
            Recommendation = report.RamTotalGb >= 16 ? "Optimal for 2K / 4K presets." : "Close heavy browser tabs while gaming."
        });

        checks.Add(new HealthCheckItem
        {
            Id = "hvci",
            FallbackTitle = "Memory Integrity (HVCI)",
            Status = CheckStatus.Pass,
            Detail = $"HVCI: {hvci}",
            Weight = 1,
            Recommendation = "Windows kernel-security feature. NITRO TAC reports it for transparency and never recommends disabling it."
        });

        checks.Add(new HealthCheckItem
        {
            Id = "vbs",
            FallbackTitle = "Virtualization-Based Security (VBS)",
            Status = CheckStatus.Pass,
            Detail = $"VBS: {vbs}",
            Weight = 1,
            Recommendation = "Windows security feature. Leave it as Windows configures it; NITRO TAC never disables it."
        });

        checks.Add(new HealthCheckItem
        {
            Id = "gpu-adapter",
            FallbackTitle = "Graphics Adapter",
            Status = !report.GpuName.Contains("Unknown", StringComparison.OrdinalIgnoreCase) ? CheckStatus.Pass : CheckStatus.Warn,
            Detail = $"{report.GpuName} (Driver {report.GpuDriver})",
            Recommendation = "Keep GPU drivers current for Vulkan / OpenGL+ stability."
        });

        checks.Add(new HealthCheckItem
        {
            Id = "gpu-pref",
            FallbackTitle = "High-Performance GPU Preference",
            Status = gpuPrefCount > 0 ? CheckStatus.Pass : CheckStatus.Warn,
            Detail = $"{gpuPrefCount} GameLoop executable(s) set to High Performance",
            Recommendation = gpuPrefCount > 0 ? "Windows prefers your dedicated GPU." : "Apply Display & Graphics profile or open Windows Graphics Settings."
        });

        checks.Add(new HealthCheckItem
        {
            Id = "firewall",
            FallbackTitle = "Windows Firewall (Public Profile)",
            Status = fwPublic ? CheckStatus.Pass : CheckStatus.Warn,
            Detail = fwPublic ? "Active (protects incoming connections)" : "Disabled on Public profile",
            Recommendation = fwPublic ? "Good baseline network protection." : "Enable Windows Defender Firewall on Public networks."
        });

        checks.Add(new HealthCheckItem
        {
            Id = "disk-space",
            FallbackTitle = "System Disk Free Space",
            Status = report.DiskFreeGb >= 20 ? CheckStatus.Pass : (report.DiskFreeGb >= 8 ? CheckStatus.Warn : CheckStatus.Fail),
            Detail = $"{report.DiskFreeGb:F1} GB free on {sysDrive.Name}",
            Recommendation = report.DiskFreeGb >= 20 ? "Healthy room for shaders & backups." : "Clear cache or free disk space."
        });

        checks.Add(new HealthCheckItem
        {
            Id = "power-plan",
            FallbackTitle = "Active Windows Power Plan",
            Status = BoostLabService.IsHighPerformancePlan(powerPlanGuid, powerPlanName)
                ? CheckStatus.Pass
                : CheckStatus.Warn,
            Detail = report.ActivePowerPlan,
            Recommendation = "Use Boost Lab Session Guard to switch temporarily to High Performance."
        });

        checks.Add(new HealthCheckItem
        {
            Id = "mouse-accel",
            FallbackTitle = "Mouse Acceleration (Pointer Precision)",
            Status = !report.MouseAccelerationEnabled ? CheckStatus.Pass : CheckStatus.Warn,
            Detail = report.MouseAccelerationEnabled ? "Enabled (may cause uneven aim)" : "Disabled (1:1 uniform aim)",
            Recommendation = report.MouseAccelerationEnabled ? "Disable in Mouse & Keys or Boost Lab." : "Configured cleanly."
        });

        checks.Add(new HealthCheckItem
        {
            Id = "gameloop-install",
            FallbackTitle = "GameLoop Installation",
            Status = report.GameLoopDetected ? CheckStatus.Pass : CheckStatus.Warn,
            Detail = report.GameLoopDetected ? (report.GameLoopPath ?? "Detected") : "Not detected (preview mode)",
            Recommendation = report.GameLoopDetected ? "Ready to optimize." : "Locate GameLoop.exe in Health & Setup."
        });

        // Core-readiness checks carry more weight than advisory security-feature checks.
        var weights = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["monitor-hz"] = 2,
            ["os-64bit"] = 2,
            ["cpu-cores"] = 2,
            ["ram-total"] = 3,
            ["hvci"] = 1,
            ["vbs"] = 1,
            ["gpu-adapter"] = 2,
            ["gpu-pref"] = 2,
            ["firewall"] = 2,
            ["disk-space"] = 2,
            ["power-plan"] = 2,
            ["mouse-accel"] = 1,
            ["gameloop-install"] = 3
        };
        foreach (var (id, weight) in weights)
        {
            var item = checks.FirstOrDefault(c => c.Id == id);
            if (item != null) item.Weight = weight;
        }

        report.ReadinessScore = CalculateScore(checks);
        return report;
    }

    public static int CalculateScore(IReadOnlyList<HealthCheckItem> checks)
    {
        if (checks.Count == 0) return 0;
        double weighted = 0;
        double weights = 0;
        foreach (var c in checks)
        {
            var w = Math.Max(1, c.Weight);
            weighted += w * (c.Status switch { CheckStatus.Pass => 100.0, CheckStatus.Warn => 65.0, _ => 20.0 });
            weights += w;
        }
        return (int)Math.Round(weighted / weights);
    }

    public static string FormatReportText(SystemReport report)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"NITRO TAC Diagnostic Report — {report.Timestamp:yyyy-MM-dd HH:mm:ss} UTC");
        sb.AppendLine($"Readiness Score: {report.ReadinessScore}/100");
        sb.AppendLine(new string('-', 64));
        foreach (var c in report.Checks)
            sb.AppendLine($"[{c.Status.ToString().ToUpperInvariant()}] {c.FallbackTitle}: {c.Detail} | {c.Recommendation}");
        return sb.ToString();
    }
}
