using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using NitroTac.Core.Models;

namespace NitroTac.Core.Services;

public sealed class HardwareTelemetryService : IDisposable
{
    // ---- PDH GPU engine usage (no kernel driver, no external dependency) ----
    private const int PDH_MORE_DATA = unchecked((int)0x800007D2);
    private const uint PDH_FMT_DOUBLE = 0x00000200;

    [StructLayout(LayoutKind.Explicit)]
    private struct PDH_FMT_COUNTERVALUE
    {
        [FieldOffset(0)] public uint CStatus;
        [FieldOffset(8)] public double DoubleValue;
    }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode, EntryPoint = "PdhOpenQueryW")]
    private static extern int PdhOpenQuery(IntPtr dataSource, IntPtr userData, out IntPtr query);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode, EntryPoint = "PdhExpandWildCardPathW")]
    private static extern int PdhExpandWildCardPath(IntPtr dataSource, string wildCardPath, IntPtr pathList,
        ref uint pathListLength, uint flags);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode, EntryPoint = "PdhAddEnglishCounterW")]
    private static extern int PdhAddEnglishCounter(IntPtr query, string fullCounterPath, IntPtr userData, out IntPtr counter);

    [DllImport("pdh.dll")]
    private static extern int PdhCollectQueryData(IntPtr query);

    [DllImport("pdh.dll")]
    private static extern int PdhGetFormattedCounterValue(IntPtr counter, uint format, out uint type,
        out PDH_FMT_COUNTERVALUE value);

    [DllImport("pdh.dll")]
    private static extern int PdhCloseQuery(IntPtr query);

    private IntPtr _gpuQuery;
    private readonly List<IntPtr> _gpuCounters = [];
    private bool _gpuInitTried;

    private void EnsureGpuQuery()
    {
        if (_gpuInitTried) return;
        _gpuInitTried = true;
        try
        {
            const string wildcard = @"\GPU Engine(*)\Utilization Percentage";
            uint size = 0;
            var rc = PdhExpandWildCardPath(IntPtr.Zero, wildcard, IntPtr.Zero, ref size, 0);
            if (rc != PDH_MORE_DATA || size == 0) return;
            var buffer = Marshal.AllocHGlobal((int)(size * 2));
            try
            {
                rc = PdhExpandWildCardPath(IntPtr.Zero, wildcard, buffer, ref size, 0);
                if (rc != 0) return;
                if (PdhOpenQuery(IntPtr.Zero, IntPtr.Zero, out _gpuQuery) != 0) return;
                var ptr = buffer;
                while (true)
                {
                    var path = Marshal.PtrToStringUni(ptr);
                    if (string.IsNullOrEmpty(path)) break;
                    if (PdhAddEnglishCounter(_gpuQuery, path, IntPtr.Zero, out var counter) == 0)
                        _gpuCounters.Add(counter);
                    ptr += (path.Length + 1) * 2;
                }
                if (_gpuCounters.Count == 0)
                {
                    _ = PdhCloseQuery(_gpuQuery);
                    _gpuQuery = IntPtr.Zero;
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        catch
        {
            _gpuQuery = IntPtr.Zero;
        }
    }

    private double ReadGpuPercent()
    {
        EnsureGpuQuery();
        if (_gpuQuery == IntPtr.Zero || _gpuCounters.Count == 0) return 0;
        try
        {
            if (PdhCollectQueryData(_gpuQuery) != 0) return 0;
            double sum = 0;
            foreach (var counter in _gpuCounters)
            {
                if (PdhGetFormattedCounterValue(counter, PDH_FMT_DOUBLE, out _, out var value) == 0 &&
                    value.CStatus is 0 or 1 && !double.IsNaN(value.DoubleValue) && value.DoubleValue > 0)
                {
                    sum += value.DoubleValue;
                }
            }
            return Math.Clamp(sum, 0, 100);
        }
        catch
        {
            return 0;
        }
    }

    public void Dispose()
    {
        if (_gpuQuery != IntPtr.Zero)
        {
            try { _ = PdhCloseQuery(_gpuQuery); } catch { }
            _gpuQuery = IntPtr.Zero;
            _gpuCounters.Clear();
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FILETIME
    {
        public uint Low;
        public uint High;
        public ulong ToUInt64() => ((ulong)High << 32) | Low;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemTimes(out FILETIME idle, out FILETIME kernel, out FILETIME user);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX buffer);

    private ulong _prevIdle;
    private ulong _prevKernel;
    private ulong _prevUser;
    private bool _hasCpuBaseline;

    public TelemetrySample CaptureSample()
    {
        var (usedGb, totalGb, usedPct) = ReadMemory();
        var cpuPct = ReadCpuPercent();
        var (glCount, glRamMb) = ReadGameLoopProcesses();

        return new TelemetrySample
        {
            Timestamp = DateTimeOffset.UtcNow,
            CpuPercent = Math.Round(cpuPct, 1),
            RamUsedGb = Math.Round(usedGb, 2),
            RamTotalGb = Math.Round(totalGb, 2),
            RamUsedPercent = Math.Round(usedPct, 1),
            GpuPercent = Math.Round(ReadGpuPercent(), 1),
            TemperatureC = null, // Honest N/A: no unsafe Ring0 driver installed
            GameLoopProcessCount = glCount,
            GameLoopRamMb = Math.Round(glRamMb, 1),
            Uptime = TimeSpan.FromMilliseconds(Environment.TickCount64)
        };
    }

    public static (double UsedGb, double TotalGb, double UsedPercent) ReadMemory()
    {
        var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        if (!GlobalMemoryStatusEx(ref mem) || mem.ullTotalPhys == 0)
            return (0, 0, 0);

        var totalGb = mem.ullTotalPhys / (1024.0 * 1024.0 * 1024.0);
        var availGb = mem.ullAvailPhys / (1024.0 * 1024.0 * 1024.0);
        var usedGb = Math.Max(0, totalGb - availGb);
        var pct = mem.dwMemoryLoad;
        return (usedGb, totalGb, pct);
    }

    private double ReadCpuPercent()
    {
        if (!GetSystemTimes(out var idleFt, out var kernelFt, out var userFt))
            return 0;

        var idle = idleFt.ToUInt64();
        var kernel = kernelFt.ToUInt64();
        var user = userFt.ToUInt64();

        if (!_hasCpuBaseline)
        {
            _prevIdle = idle;
            _prevKernel = kernel;
            _prevUser = user;
            _hasCpuBaseline = true;
            return 0;
        }

        var dIdle = idle - _prevIdle;
        var dKernel = kernel - _prevKernel;
        var dUser = user - _prevUser;
        _prevIdle = idle;
        _prevKernel = kernel;
        _prevUser = user;

        var total = dKernel + dUser;
        if (total == 0)
            return 0;

        var busy = total > dIdle ? total - dIdle : 0;
        return Math.Clamp((busy * 100.0) / total, 0.0, 100.0);
    }

    public static (int Count, double TotalRamMb) ReadGameLoopProcesses()
    {
        int count = 0;
        long bytes = 0;
        try
        {
            foreach (var p in Process.GetProcesses())
            {
                using (p)
                {
                    try
                    {
                        if (!GameLoopDetector.IsGameLoopProcess(p)) continue;
                        count++;
                        bytes += p.WorkingSet64;
                    }
                    catch { }
                }
            }
        }
        catch { }
        return (count, bytes / (1024.0 * 1024.0));
    }

    public static string ReadCpuName()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
            return (key?.GetValue("ProcessorNameString") as string)?.Trim() ?? $"{Environment.ProcessorCount}-Core Processor";
        }
        catch
        {
            return $"{Environment.ProcessorCount}-Core Processor";
        }
    }

    public static (string Name, string Driver) ReadPrimaryGpuInfo()
    {
        try
        {
            const string classPath = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";
            using var root = Registry.LocalMachine.OpenSubKey(classPath);
            if (root != null)
            {
                string? fallbackName = null;
                string? fallbackDriver = null;
                foreach (var sub in root.GetSubKeyNames())
                {
                    if (sub.Length != 4 || !sub.All(char.IsDigit))
                        continue;
                    using var adapter = root.OpenSubKey(sub);
                    var desc = adapter?.GetValue("DriverDesc") as string;
                    var drv = adapter?.GetValue("DriverVersion") as string ?? "N/A";
                    if (string.IsNullOrWhiteSpace(desc))
                        continue;

                    // Prefer discrete GPU over virtual/basic adapters
                    if (!desc.Contains("Basic", StringComparison.OrdinalIgnoreCase) &&
                        !desc.Contains("Virtual", StringComparison.OrdinalIgnoreCase))
                    {
                        if (desc.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) ||
                            desc.Contains("Radeon", StringComparison.OrdinalIgnoreCase) ||
                            desc.Contains("Arc", StringComparison.OrdinalIgnoreCase))
                            return (desc.Trim(), drv.Trim());

                        fallbackName ??= desc.Trim();
                        fallbackDriver ??= drv.Trim();
                    }
                }
                if (fallbackName != null)
                    return (fallbackName, fallbackDriver ?? "N/A");
            }
        }
        catch { }
        return ("Unknown GPU", "N/A");
    }
}
