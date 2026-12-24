using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using NitroTac.Core.Models;

namespace NitroTac.Core.Services;

public sealed record CacheScanResult(string FolderPath, int FileCount, long TotalBytes, bool Exists);

public sealed record PowerPlanInfo(string Guid, string Name, bool IsActive);

public sealed class BoostLabService
{
    public const string HighPerformanceGuid = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";
    public const string BalancedGuid = "381b4222-f694-41f0-9685-ff5bb260df2e";
    public const string UltimatePerformanceGuid = "e9a42b02-d5df-448d-aa00-03f14749eb61";
    private static readonly Regex GuidRegex = new(@"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}", RegexOptions.Compiled);

    private const int ProcessPowerThrottling = 4;
    private const uint PROCESS_POWER_THROTTLING_CURRENT_VERSION = 1;
    private const uint PROCESS_POWER_THROTTLING_EXECUTION_SPEED = 0x1;

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_POWER_THROTTLING_STATE
    {
        public uint Version;
        public uint ControlMask;
        public uint StateMask;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetProcessInformation(
        IntPtr hProcess,
        int ProcessInformationClass,
        ref PROCESS_POWER_THROTTLING_STATE ProcessInformation,
        int ProcessInformationSize);

    [DllImport("winmm.dll")]
    private static extern uint timeBeginPeriod(uint uPeriod);

    [DllImport("winmm.dll")]
    private static extern uint timeEndPeriod(uint uPeriod);

    private static int _timerActive;

    public static bool IsHighResolutionTimerActive => Volatile.Read(ref _timerActive) == 1;

    public static bool SetHighResolutionTimer(bool enable)
    {
        try
        {
            if (enable)
            {
                if (Interlocked.CompareExchange(ref _timerActive, 1, 0) == 0)
                {
                    if (timeBeginPeriod(1) != 0)
                    {
                        Volatile.Write(ref _timerActive, 0);
                        return false;
                    }
                }
                return IsHighResolutionTimerActive;
            }

            if (Interlocked.Exchange(ref _timerActive, 0) == 1)
                _ = timeEndPeriod(1);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static bool DisablePowerThrottlingForProcess(Process proc)
    {
        try
        {
            var state = new PROCESS_POWER_THROTTLING_STATE
            {
                Version = PROCESS_POWER_THROTTLING_CURRENT_VERSION,
                ControlMask = PROCESS_POWER_THROTTLING_EXECUTION_SPEED,
                StateMask = 0 // 0 = disable EcoQoS / throttling for maximum frame-time stability
            };
            return SetProcessInformation(
                proc.Handle,
                ProcessPowerThrottling,
                ref state,
                Marshal.SizeOf<PROCESS_POWER_THROTTLING_STATE>());
        }
        catch
        {
            return false;
        }
    }

    public static (string? Guid, string Name) GetActivePowerPlan()
    {
        var output = RunPowerCfg("/getactivescheme");
        var match = GuidRegex.Match(output);
        var guid = match.Success ? match.Value.ToLowerInvariant() : null;
        var parenIdx = output.IndexOf('(');
        var closeIdx = output.LastIndexOf(')');
        var name = (parenIdx >= 0 && closeIdx > parenIdx)
            ? output[(parenIdx + 1)..closeIdx].Trim()
            : "Unknown";
        return (guid, name);
    }

    public static bool SetPowerPlan(string guid)
    {
        if (!GuidRegex.IsMatch(guid))
            return false;
        return ProcessRunner.Run("powercfg.exe", $"/setactive {guid}", 6000).Succeeded;
    }

    /// <summary>Lists installed Windows power schemes from powercfg (GUID, display name, active marker).</summary>
    public static List<PowerPlanInfo> ListPowerPlans()
    {
        var plans = new List<PowerPlanInfo>();
        foreach (var raw in RunPowerCfg("/list").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            var match = GuidRegex.Match(line);
            if (!match.Success) continue;
            var open = line.IndexOf('(');
            var close = open >= 0 ? line.IndexOf(')', open + 1) : -1;
            if (open < 0 || close < 0) continue;
            var name = line[(open + 1)..close].Trim();
            var isActive = line[(close + 1)..].Contains('*');
            plans.Add(new PowerPlanInfo(match.Value.ToLowerInvariant(), name, isActive));
        }
        return plans;
    }

    /// <summary>Finds an already-installed Ultimate Performance scheme (canonical GUID or display name, including duplicated GUIDs).</summary>
    public static PowerPlanInfo? FindUltimatePerformancePlan() =>
        ListPowerPlans().FirstOrDefault(p =>
            p.Guid.Equals(UltimatePerformanceGuid, StringComparison.OrdinalIgnoreCase) ||
            p.Name.Contains("Ultimate", StringComparison.OrdinalIgnoreCase) ||
            p.Name.Contains("فائق", StringComparison.Ordinal));

    /// <summary>
    /// Returns the GUID of an existing Ultimate Performance plan, creating it once only if none is installed.
    /// Never calls -duplicatescheme when a matching plan already exists, so repeated use cannot create duplicates.
    /// </summary>
    public static string? EnsureUltimatePerformancePlan(out string note)
    {
        var existing = FindUltimatePerformancePlan();
        if (existing != null)
        {
            note = $"Ultimate Performance plan found ({existing.Guid}).";
            return existing.Guid;
        }

        var result = ProcessRunner.Run("powercfg.exe", $"/duplicatescheme {UltimatePerformanceGuid}", 8000);
        var match = GuidRegex.Match(result.StdOut);
        if (result.Succeeded && match.Success)
        {
            var guid = match.Value.ToLowerInvariant();
            if (ListPowerPlans().Any(p => p.Guid.Equals(guid, StringComparison.OrdinalIgnoreCase)))
            {
                note = $"Created Ultimate Performance plan ({guid}).";
                return guid;
            }
        }

        note = "Ultimate Performance plan is not installed and could not be created (powercfg -duplicatescheme may require administrator rights).";
        return null;
    }

    public static string NormalizePowerPlanMode(string? mode) =>
        string.Equals(mode?.Trim(), "ultimate", StringComparison.OrdinalIgnoreCase) ? "ultimate" : "high";

    /// <summary>
    /// Picks the performance plan Session Guard should activate. Keeps High Performance when installed;
    /// falls back to an installed Ultimate Performance scheme when High Performance was removed from Windows.
    /// </summary>
    public static (string Guid, string Name, string Note) ResolvePerformancePlan(bool ultimate)
    {
        var plans = ListPowerPlans();
        if (ultimate)
        {
            var ultimateGuid = EnsureUltimatePerformancePlan(out var ultimateNote);
            if (ultimateGuid != null)
                return (ultimateGuid, "Ultimate Performance", ultimateNote);
            return (HighPerformanceGuid, "High Performance", ultimateNote + " Falling back to High Performance.");
        }

        if (plans.Any(p => p.Guid.Equals(HighPerformanceGuid, StringComparison.OrdinalIgnoreCase)))
            return (HighPerformanceGuid, "High Performance", string.Empty);
        var installedUltimate = FindUltimatePerformancePlan();
        if (installedUltimate != null)
            return (installedUltimate.Guid, "Ultimate Performance", "High Performance plan is not installed; using the installed Ultimate Performance plan.");
        return (HighPerformanceGuid, "High Performance", string.Empty);
    }

    /// <summary>Detects High Performance / Ultimate Performance independently of the localized plan name.</summary>
    public static bool IsHighPerformancePlan(string? guid, string? name)
    {
        if (!string.IsNullOrWhiteSpace(guid))
        {
            if (guid.Equals(HighPerformanceGuid, StringComparison.OrdinalIgnoreCase) ||
                guid.Equals(UltimatePerformanceGuid, StringComparison.OrdinalIgnoreCase))
                return true;
            // Windows assigns a new GUID to a duplicated Ultimate Performance scheme; accept only its exact name
            // (never generic "High" labels), so Balanced / unknown GUIDs stay false.
            return !string.IsNullOrWhiteSpace(name) &&
                   (name.Contains("Ultimate Performance", StringComparison.OrdinalIgnoreCase) ||
                    name.Contains("الأداء الفائق", StringComparison.Ordinal));
        }
        return !string.IsNullOrWhiteSpace(name) &&
               (name.Contains("High", StringComparison.OrdinalIgnoreCase) ||
                name.Contains("Ultimate", StringComparison.OrdinalIgnoreCase) ||
                name.Contains("فائق", StringComparison.Ordinal));
    }

    public static int ApplyProcessTuning(BoostOptions options, Action<string>? log = null, ICollection<int>? tunedPids = null)
    {
        int tuned = 0;
        var totalCores = Environment.ProcessorCount;
        var reserve = options.ObsFriendlyMode ? Math.Max(2, options.ReservedCoresForOs) : Math.Max(0, options.ReservedCoresForOs);
        // A custom CPU mask chosen by the user wins over the automatic "reserve OS cores" mask.
        long mask = options.AffinityMaskOverride > 0
            ? options.AffinityMaskOverride & BuildAllCoresMask(totalCores)
            : BuildAffinityMask(totalCores, reserve);

        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                // Shared classifier: ambiguous names (AndroidEmulator, aow_exe, ...) only count when
                // their executable actually lives in a GameLoop folder.
                if (!GameLoopDetector.IsGameLoopProcess(p)) continue;
                try
                {
                    if (options.HighProcessPriority)
                    {
                        var desired = options.ObsFriendlyMode
                            ? ProcessPriorityClass.AboveNormal
                            : options.PriorityLevel switch
                            {
                                "Normal" => ProcessPriorityClass.Normal,
                                "High" => ProcessPriorityClass.High,
                                _ => ProcessPriorityClass.AboveNormal
                            };
                        p.PriorityClass = desired;
                    }

                    if (options.ApplyCpuAffinity && totalCores > 2 && mask > 0)
                        p.ProcessorAffinity = new IntPtr(mask);

                    DisablePowerThrottlingForProcess(p);

                    tuned++;
                    tunedPids?.Add(p.Id);
                }
                catch (Exception ex)
                {
                    log?.Invoke($"Skipped {p.ProcessName} (PID {p.Id}): {ex.Message}");
                }
            }
        }
        return tuned;
    }

    public static long BuildAllCoresMask(int totalLogicalCores)
    {
        var count = Math.Clamp(totalLogicalCores, 0, 63);
        return count >= 63 ? long.MaxValue : (1L << count) - 1;
    }

    public static long BuildAffinityMask(int totalLogicalCores, int reservedForOs)
    {
        var usable = Math.Clamp(totalLogicalCores - Math.Max(0, reservedForOs), 1, Math.Min(63, totalLogicalCores));
        long mask = 0;
        // Assign the upper cores when reserving cores 0..r-1 for OS/OBS interrupts
        int startCore = Math.Max(0, Math.Min(totalLogicalCores, 63) - usable);
        for (int i = startCore; i < Math.Min(totalLogicalCores, 63); i++)
            mask |= (1L << i);
        return mask;
    }

    public static IReadOnlyList<string> DiscoverCacheFolders(GameLoopInstallInfo install)
    {
        var candidates = new List<string>();
        void AddIfExists(string? p)
        {
            if (!string.IsNullOrWhiteSpace(p) && Directory.Exists(p) &&
                !candidates.Contains(p, StringComparer.OrdinalIgnoreCase))
                candidates.Add(p);
        }

        AddIfExists(install.UiCacheFolder);
        if (!string.IsNullOrWhiteSpace(install.RootPath))
        {
            AddIfExists(Path.Combine(install.RootPath, "UI", "ShaderCache"));
            AddIfExists(Path.Combine(install.RootPath, "UI", "Temp"));
            AddIfExists(Path.Combine(install.RootPath, "Cache"));
            AddIfExists(Path.Combine(install.RootPath, "ShaderCache"));
            AddIfExists(Path.Combine(install.RootPath, "Temp"));
            AddIfExists(Path.Combine(install.RootPath, "ano_tmp"));
            AddIfExists(Path.Combine(install.RootPath, "logs"));
            var parent = Directory.GetParent(install.RootPath)?.FullName;
            if (parent != null)
            {
                AddIfExists(Path.Combine(parent, "Cache"));
                AddIfExists(Path.Combine(parent, "ShaderCache"));
                AddIfExists(Path.Combine(parent, "Temp"));
                AddIfExists(Path.Combine(parent, "Log"));
            }
        }

        var localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roamingApp = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        AddIfExists(Path.Combine(localApp, "GameLoop", "Cache"));
        AddIfExists(Path.Combine(localApp, "GameLoop", "ShaderCache"));
        AddIfExists(Path.Combine(localApp, "Tencent", "TxGameAssistant", "Cache"));
        AddIfExists(Path.Combine(roamingApp, "Tencent", "TxGameAssistant", "Cache"));
        AddIfExists(Path.Combine(roamingApp, "GameLoop", "Cache"));
        AddIfExists(Path.Combine(roamingApp, "GameLoop", "logs"));

        // Always include Windows %TEMP% and C:\Windows\Temp. Prefetch is intentionally excluded:
        // clearing it degrades cold-start performance and is not a GameLoop cache.
        AddIfExists(Path.GetTempPath());
        AddIfExists(Path.Combine(winDir, "Temp"));

        return candidates;
    }

    private static IEnumerable<string> SafeEnumerateFiles(string rootFolder, bool recursive)
    {
        var pending = new Stack<string>();
        pending.Push(rootFolder);

        while (pending.Count > 0)
        {
            var current = pending.Pop();
            string[] files = [];
            try { files = Directory.GetFiles(current); }
            catch { }

            foreach (var f in files)
                yield return f;

            if (!recursive) continue;
            string[] dirs = [];
            try { dirs = Directory.GetDirectories(current); }
            catch { }

            foreach (var d in dirs)
                pending.Push(d);
        }
    }

    public static CacheScanResult ScanCache(GameLoopInstallInfo install)
    {
        var folders = DiscoverCacheFolders(install);
        if (folders.Count == 0)
            return new CacheScanResult("Not detected", 0, 0, false);

        int count = 0;
        long bytes = 0;
        foreach (var folder in folders)
        {
            foreach (var file in SafeEnumerateFiles(folder, recursive: true))
            {
                try
                {
                    bytes += new FileInfo(file).Length;
                    count++;
                }
                catch { }
            }
        }

        var label = $"{folders.Count} cache locations (GameLoop + %TEMP% + Windows Temp)";
        return new CacheScanResult(label, count, bytes, true);
    }

    public static (int DeletedFiles, long FreedBytes, int SkippedFiles) CleanCache(GameLoopInstallInfo install)
    {
        int deleted = 0;
        int skipped = 0;
        long freed = 0;

        var folders = DiscoverCacheFolders(install);
        foreach (var folder in folders)
        {
            try
            {
                if (!Directory.Exists(folder)) continue;

                var files = SafeEnumerateFiles(folder, recursive: true).ToList();

                foreach (var file in files)
                {
                    try
                    {
                        var info = new FileInfo(file);
                        var len = info.Length;
                        File.Delete(file);
                        deleted++;
                        freed += len;
                    }
                    catch { skipped++; }
                }

                // Try removing empty subdirectories inside temp/cache folders
                try
                {
                    foreach (var dir in Directory.GetDirectories(folder, "*", SearchOption.AllDirectories)
                        .OrderByDescending(d => d.Length))
                    {
                        try
                        {
                            if (Directory.GetFileSystemEntries(dir).Length == 0)
                                Directory.Delete(dir, false);
                        }
                        catch { }
                    }
                }
                catch { }
            }
            catch { }
        }
        return (deleted, freed, skipped);
    }

    public static (int DeletedFiles, long FreedBytes, int SkippedFiles) CleanCache(string folderPath)
    {
        if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
            return (0, 0, 0);
        if (!IsSafeCleanupRoot(folderPath))
            return (0, 0, 0);

        int deleted = 0;
        int skipped = 0;
        long freed = 0;

        foreach (var file in SafeEnumerateFiles(folderPath, recursive: true))
        {
            try
            {
                var len = new FileInfo(file).Length;
                File.Delete(file);
                deleted++;
                freed += len;
            }
            catch { skipped++; }
        }
        return (deleted, freed, skipped);
    }

    private static bool IsSafeCleanupRoot(string folderPath)
    {
        try
        {
            var full = Path.GetFullPath(folderPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (full.Length <= 3) return false; // drive root like C:\
            var root = Path.GetPathRoot(full)?.TrimEnd(Path.DirectorySeparatorChar);
            if (string.Equals(full, root, StringComparison.OrdinalIgnoreCase)) return false;
            var winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd(Path.DirectorySeparatorChar);
            if (string.Equals(full, winDir, StringComparison.OrdinalIgnoreCase)) return false;
            if (string.Equals(full, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase)) return false;
            // Never delete application/system folders themselves; require a cache/temp-looking leaf.
            var leaf = Path.GetFileName(full);
            string[] allowedLeaves = ["Cache", "ShaderCache", "Temp", "tmp", "ano_tmp", "logs", "Log"];
            if (!allowedLeaves.Any(a => string.Equals(a, leaf, StringComparison.OrdinalIgnoreCase)) &&
                !string.Equals(full, Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
                return false;
            return true;
        }
        catch
        {
            return false;
        }
    }

    public sealed record FrameStabilitySnapshot(double AvgFrameMs, double P1LowFps, double P01LowFps, bool Stable, int SampleCount);

    public sealed record DynamicFpsRecommendation(int RecommendedCap, int CurrentCap, bool ShouldLower, string Reason);

    private static readonly Queue<double> _frameTimeQueue = new();
    private static readonly object _frameTimeLock = new();

    public static void RecordFrameTime(double frameTimeMs)
    {
        lock (_frameTimeLock)
        {
            _frameTimeQueue.Enqueue(frameTimeMs);
            if (_frameTimeQueue.Count > 600) _frameTimeQueue.Dequeue();
        }
    }

    public static FrameStabilitySnapshot AnalyzeFrameStability()
    {
        lock (_frameTimeLock)
        {
            if (_frameTimeQueue.Count == 0) return new FrameStabilitySnapshot(0, 0, 0, false, 0);
            var samples = _frameTimeQueue.ToArray();
            var avg = samples.Average();
            var sorted = samples.OrderBy(x => x).ToArray();
            var p1Idx = Math.Clamp((int)Math.Ceiling(samples.Length * 0.01) - 1, 0, samples.Length - 1);
            var p01Idx = Math.Clamp((int)Math.Ceiling(samples.Length * 0.001) - 1, 0, samples.Length - 1);
            var p1LowFps = 1000.0 / sorted[p1Idx];
            var p01LowFps = 1000.0 / sorted[p01Idx];
            var stable = avg < 16.67 && p1LowFps > 45;
            return new FrameStabilitySnapshot(avg, p1LowFps, p01LowFps, stable, samples.Length);
        }
    }

    public static DynamicFpsRecommendation RecommendDynamicFpsCap(int currentCap, double cpuLoadPercent, double gpuLoadPercent, double avgFrameMs)
    {
        var load = Math.Max(cpuLoadPercent, gpuLoadPercent);
        var recommended = currentCap;
        var shouldLower = false;
        var reason = "Within target range";

        if (load > 85 || avgFrameMs > 20.0)
        {
            recommended = currentCap <= 60 ? 30 : (currentCap <= 90 ? 60 : 90);
            shouldLower = true;
            reason = $"High system load ({load:F0}%) or frame time {avgFrameMs:F1}ms — lowering cap to reduce stutter.";
        }
        else if (load < 50 && avgFrameMs < 8.0 && currentCap < 120)
        {
            recommended = Math.Min(120, currentCap + 30);
            reason = "Low load — headroom available for higher cap.";
        }

        return new DynamicFpsRecommendation(recommended, currentCap, shouldLower, reason);
    }

    public static int LockProcessPriority(Process proc, ProcessPriorityClass desired)
    {
        try
        {
            if (proc.PriorityClass != desired)
                proc.PriorityClass = desired;
            return 1;
        }
        catch { return 0; }
    }

    public static int ReapplyTuningToGameLoop(BoostOptions options, Action<string>? log = null)
    {
        int tuned = 0;
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                if (!GameLoopDetector.IsGameLoopProcess(p)) continue;
                try
                {
                    if (options.HighProcessPriority)
                    {
                        var desired = options.ObsFriendlyMode
                            ? ProcessPriorityClass.AboveNormal
                            : options.PriorityLevel switch
                            {
                                "Normal" => ProcessPriorityClass.Normal,
                                "High" => ProcessPriorityClass.High,
                                _ => ProcessPriorityClass.AboveNormal
                            };
                        if (p.PriorityClass != desired)
                        {
                            p.PriorityClass = desired;
                            tuned++;
                        }
                    }
                    if (options.ApplyCpuAffinity)
                    {
                        var mask = options.AffinityMaskOverride > 0
                            ? options.AffinityMaskOverride & BuildAllCoresMask(Environment.ProcessorCount)
                            : BuildAffinityMask(Environment.ProcessorCount, Math.Max(0, options.ReservedCoresForOs));
                        if (p.ProcessorAffinity.ToInt64() != mask)
                        {
                            p.ProcessorAffinity = new IntPtr(mask);
                            tuned++;
                        }
                    }
                    DisablePowerThrottlingForProcess(p);
                }
                catch (Exception ex)
                {
                    log?.Invoke($"Skipped {p.ProcessName} (PID {p.Id}): {ex.Message}");
                }
            }
        }
        return tuned;
    }

    private static string RunPowerCfg(string args) =>
        ProcessRunner.Run("powercfg.exe", args, 5000).StdOut;
}
