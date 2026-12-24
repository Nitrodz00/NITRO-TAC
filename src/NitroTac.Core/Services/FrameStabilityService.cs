using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace NitroTac.Core.Services;

public sealed record TopConsumerInfo(string Name, int Instances, double WorkingSetMb);

public sealed record FrameStabilityReport(
    double TotalRamGb,
    double FreeRamGb,
    string PowerPlanName,
    bool HighPerformancePlan,
    int RefreshHz,
    bool? GameModeEnabled,
    bool? GameDvrEnabled,
    bool? SystemDriveIsHdd,
    IReadOnlyList<TopConsumerInfo> TopConsumers,
    int GameLoopProcessCount,
    bool ObsRunning,
    bool DiscordRunning,
    bool ChromeRunning);

/// <summary>
/// Read-only stutter / frame-stability diagnostics. Never changes Windows Security, Defender, game files or priorities;
/// tuning itself stays in Boost Lab's Session Guard options.
/// </summary>
public static class FrameStabilityService
{
    private static readonly HashSet<string> Excluded = new(StringComparer.OrdinalIgnoreCase)
    {
        "System", "Idle", "Registry", "Memory Compression", "Secure System", "vmmem", "vmmemWSL"
    };

    public static FrameStabilityReport Analyze()
    {
        try
        {
            var (usedGb, totalGb, _) = HardwareTelemetryService.ReadMemory();
            var freeGb = Math.Max(0, totalGb - usedGb);
            var plan = BoostLabService.GetActivePowerPlan();
            var planName = plan.Name;
            var highPerf = BoostLabService.IsHighPerformancePlan(plan.Guid, planName);
            var (_, _, refreshHz) = SystemIntegrationService.GetMonitorDisplayMode();
            var gameMode = ReadHkcUInt("Software\\Microsoft\\GameBar", "AutoGameModeEnabled");
            var dvr = ReadHkcUInt("System\\GameConfigStore", "GameDVR_Enabled");
            var systemRoot = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
            var isHdd = QueryDriveIncursSeekPenalty(systemRoot);

            var consumers = new List<TopConsumerInfo>();
            int gameLoopCount = 0;
            var obs = false;
            var discord = false;
            var chrome = false;
            var self = Environment.ProcessId;
            string selfName;
            using (var selfProc = Process.GetCurrentProcess())
                selfName = selfProc.ProcessName;
            try
            {
                var groups = new Dictionary<string, (int Count, long Bytes)>(StringComparer.OrdinalIgnoreCase);
                foreach (var p in Process.GetProcesses())
                {
                    using (p)
                    {
                        try
                        {
                            if (p.Id == self) continue;
                            var name = p.ProcessName;
                            if (string.IsNullOrWhiteSpace(name) || Excluded.Contains(name)) continue;
                            if (name.Equals(selfName, StringComparison.OrdinalIgnoreCase)) continue;
                            if (GameLoopDetector.IsGameLoopProcess(p))
                            {
                                gameLoopCount++;
                                continue;
                            }
                            if (name.StartsWith("obs", StringComparison.OrdinalIgnoreCase)) obs = true;
                            if (name.StartsWith("Discord", StringComparison.OrdinalIgnoreCase)) discord = true;
                            if (name.Contains("chrome", StringComparison.OrdinalIgnoreCase) || name.Contains("msedge", StringComparison.OrdinalIgnoreCase)) chrome = true;
                            var ws = p.WorkingSet64;
                            if (groups.TryGetValue(name, out var cur)) groups[name] = (cur.Count + 1, cur.Bytes + ws);
                            else groups[name] = (1, ws);
                        }
                        catch { }
                    }
                }
                consumers = groups
                    .Select(kv => new TopConsumerInfo(kv.Key, kv.Value.Count, kv.Value.Bytes / (1024.0 * 1024.0)))
                    .Where(c => c.WorkingSetMb >= 150)
                    .OrderByDescending(c => c.WorkingSetMb)
                    .Take(5)
                    .ToList();
            }
            catch { }

            return new FrameStabilityReport(
                totalGb, freeGb, string.IsNullOrWhiteSpace(planName) ? "Unknown" : planName, highPerf,
                refreshHz, gameMode, dvr, isHdd, consumers, gameLoopCount, obs, discord, chrome);
        }
        catch
        {
            return new FrameStabilityReport(0, 0, "Unknown", false, 0, null, null, null, [], 0, false, false, false);
        }
    }

    private static bool? ReadHkcUInt(string subKey, string valueName)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(subKey);
            var raw = key?.GetValue(valueName);
            if (raw == null) return null;
            return Convert.ToInt32(raw) != 0;
        }
        catch
        {
            return null;
        }
    }

    private const uint GenericRead = 0x80000000;
    private const uint FileShareReadWrite = 0x00000003;
    private const uint OpenExisting = 3;
    private const uint IoctlStorageQueryProperty = 0x0002D1400;
    private const int StorageDeviceSeekPenaltyProperty = 7;
    private static readonly IntPtr InvalidHandle = new(-1);

    [StructLayout(LayoutKind.Sequential)]
    private struct StoragePropertyQuery
    {
        public int PropertyId;
        public int QueryType;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateFile(string fileName, uint desiredAccess, uint shareMode,
        IntPtr securityAttributes, uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(IntPtr device, uint ioControlCode,
        IntPtr inBuffer, uint inBufferSize, IntPtr outBuffer, uint outBufferSize, out uint bytesReturned, IntPtr overlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);

    /// <summary>Returns true when the drive reports a seek penalty (HDD), false for SSD, null when unknown.</summary>
    private static bool? QueryDriveIncursSeekPenalty(string rootPath)
    {
        var handle = IntPtr.Zero;
        var buffer = IntPtr.Zero;
        try
        {
            var letter = rootPath.TrimEnd('\\');
            if (letter.Length > 2 && letter.EndsWith(':')) letter = letter[..2];
            if (letter.Length != 2 || letter[1] != ':') return null;

            handle = CreateFile($@"\\.\{letter}", GenericRead, FileShareReadWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
            if (handle == IntPtr.Zero || handle == InvalidHandle) return null;

            var query = new StoragePropertyQuery { PropertyId = StorageDeviceSeekPenaltyProperty, QueryType = 0 };
            const int outSize = 512;
            buffer = Marshal.AllocHGlobal(outSize);
            Marshal.StructureToPtr(query, buffer, false);
            if (!DeviceIoControl(handle, IoctlStorageQueryProperty, buffer, (uint)Marshal.SizeOf<StoragePropertyQuery>(),
                    buffer, outSize, out _, IntPtr.Zero))
                return null;

            var size = Marshal.ReadInt32(buffer, 4);
            if (size < 9) return null;
            return Marshal.ReadByte(buffer, 8) != 0;
        }
        catch
        {
            return null;
        }
        finally
        {
            if (buffer != IntPtr.Zero) Marshal.FreeHGlobal(buffer);
            if (handle != IntPtr.Zero && handle != InvalidHandle) CloseHandle(handle);
        }
    }
}
