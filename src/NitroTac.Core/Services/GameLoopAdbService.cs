using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace NitroTac.Core.Services;

public sealed record AdbStatus(bool Found, bool Enabled, string? AdbPath, bool GuestOnline, int Port, string Note);

/// <summary>
/// GameLoop 7.x exposes a local ADB bridge. On the verified 7.0.209 install the bridge listens
/// on 127.0.0.1:5555 (GLABoxHeadless), with legacy builds using 21503/21505/21507. The guest
/// shell is unrooted (ro.debuggable=0), so game-private paths such as /data/data/com.tencent.ig
/// are not reachable; the shared Android data save folder (Android/data/.../SaveGames on
/// /sdcard, group ext_data_rw) IS readable/writable by the shell user and is used only by the
/// explicit, opt-in experimental PubgInGameGraphicsService action.
/// </summary>
public static class GameLoopAdbService
{
    // 5555 is the verified GameLoop 7.0.209 bridge port; legacy ports follow as fallbacks.
    // TAC / GLABox builds (7.0.19.x) may pick other loopback ports, so the probe also scans the
    // live loopback listening set as the first-priority candidate source.
    private static readonly int[] CandidatePorts = [5555, 21503, 21505, 21507];
    private static readonly Regex LoopbackDeviceRegex =
        new(@"^\s*127\.0\.0\.1:(\d+)\s+device\b", RegexOptions.Multiline | RegexOptions.Compiled);

    public static (bool Enabled, string Note) EnsureAdbEnabled()
    {
        try
        {
            using var common = Registry.CurrentUser.CreateSubKey(GameLoopDetector.GameLoop7CommonSubKey);
            if (common == null) return (false, "GameLoop registry key not found.");
            // Common subkey stores AndroidAdbMode as REG_DWORD.
            common.SetValue("AndroidAdbMode", 1, RegistryValueKind.DWord);
            // App subkey stores it as REG_QWORD.
            using var app = Registry.CurrentUser.CreateSubKey(GameLoopDetector.GameLoop7AppSubKey);
            app?.SetValue("AndroidAdbMode", 1L, RegistryValueKind.QWord);
            return (true, "ADB bridge enabled in GameLoop (auto on next emulator start).");
        }
        catch (Exception ex)
        {
            return (false, $"ADB enable failed: {ex.Message}");
        }
    }

    /// <summary>Locates the adb.exe shipped inside the detected GameLoop install.</summary>
    public static string? FindAdbExe(GameLoopInstallInfo install)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(install.RootPath) && Directory.Exists(install.RootPath))
            {
                var direct = Path.Combine(install.RootPath, "adb.exe");
                if (File.Exists(direct)) return direct;
            }

            var bases = new List<string>();
            foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
            {
                bases.Add(Path.Combine(drive.RootDirectory.FullName, "GameLoop"));
                bases.Add(Path.Combine(drive.RootDirectory.FullName, "Program Files", "GameLoop"));
                bases.Add(Path.Combine(drive.RootDirectory.FullName, "Program Files (x86)", "GameLoop"));
                bases.Add(Path.Combine(drive.RootDirectory.FullName, "TxGameAssistant"));
            }
            if (!string.IsNullOrWhiteSpace(install.RootPath))
            {
                bases.Add(install.RootPath);
                var parent = Directory.GetParent(install.RootPath)?.FullName;
                if (!string.IsNullOrWhiteSpace(parent)) bases.Add(parent);
            }

            foreach (var b in bases.Where(x => !string.IsNullOrEmpty(x) && Directory.Exists(x)))
            {
                try
                {
                    var found = Directory.EnumerateFiles(b, "adb.exe", SearchOption.AllDirectories)
                        .OrderByDescending(File.GetLastWriteTimeUtc)
                        .FirstOrDefault();
                    if (found != null) return found;
                }
                catch
                {
                    // Access denied in one subtree must not abort the whole search.
                }
            }
        }
        catch
        {
        }
        return null;
    }

    /// <summary>
    /// Discovers which loopback ADB bridge port(s) GameLoop actually owns on this machine:
    /// the listening local-sockets snapshot (fast, no subprocess) plus "adb devices" output from
    /// the bundled adb.exe, merged with the verified/legacy port list. Ordering: live-evidence
    /// ports first, then known candidates; every value stays a local loopback port.
    /// </summary>
    public static int[] DiscoverLoopbackPorts(string? adbExe = null)
    {
        var ports = new List<int>(CandidatePorts);
        try
        {
            var netstat = ProcessRunner.Run("netstat.exe", @"-a -n -p TCP", 8000);
            foreach (var line in netstat.StdOut.Split('\n'))
            {
                if (!line.Contains("LISTENING", StringComparison.OrdinalIgnoreCase)) continue;
                var m = LocalListenRegex.Match(line);
                if (m.Success && int.TryParse(m.Groups[1].Value, out var port))
                    ports.Add(port);
            }
        }
        catch
        {
            // netstat unavailable — fall back to the known candidate list only.
        }
        if (!string.IsNullOrWhiteSpace(adbExe) && File.Exists(adbExe))
        {
            try
            {
                var devices = ProcessRunner.Run(adbExe!, "devices -l", 6000);
                foreach (Match m in LoopbackDeviceRegex.Matches(devices.StdOut))
                {
                    if (int.TryParse(m.Groups[1].Value, out var port))
                        ports.Add(port);
                }
            }
            catch
            {
                // adb not yet initialized — the port list from netstat/knowns still applies.
            }
        }
        var ordered = ports
            .Where(p => p > 0 && p <= 65535)
            .Distinct()
            .OrderBy(p => CandidatePorts.Contains(p) ? 0 : 1)
            .ThenBy(p => p)
            .Take(64)
            .ToArray();
        return ordered.Length > 0 ? ordered : CandidatePorts;
    }

    private static readonly Regex LocalListenRegex = new(@"^\s+TCP\s+127\.0\.0\.1:(\d+)\s+0\.0\.0\.0:0\s+LISTENING", RegexOptions.Compiled);

    /// <summary>
    /// Returns the serial of a connected loopback ADB device (e.g. "127.0.0.1:5555") when the bundled
    /// adb.exe already reports one — including TAC/GLABox builds whose bridge port is not 5555.
    /// Falls back to null so callers keep their historical serial assumption.
    /// </summary>
    public static string? FindActiveSerial(string? adbExe)
    {
        if (string.IsNullOrWhiteSpace(adbExe) || !File.Exists(adbExe)) return null;
        try
        {
            var devices = ProcessRunner.Run(adbExe, "devices -l", 6000);
            var match = LoopbackDeviceRegex.Match(devices.StdOut);
            return match.Success
                ? "127.0.0.1:" + (int.TryParse(match.Groups[1].Value, out var p) ? p : 5555)
                : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Probes GameLoop's local ADB bridge. Tries dynamically discovered live ports first (TAC/GLABox
    /// builds may use other loopback ports than the verified 5555), then the known candidates; runs
    /// "adb connect" and looks for a connected loopback device entry. Every subprocess call is bounded.
    /// </summary>
    public static AdbStatus ProbeBridge(GameLoopInstallInfo install, int timeoutMs = 12000)
    {
        var adbExe = FindAdbExe(install);
        if (adbExe == null)
            return new AdbStatus(false, Enabled: false, null, false, -1, "adb.exe not found in GameLoop install.");

        var (enabled, _) = EnabledFromRegistry();
        var livePorts = DiscoverLoopbackPorts(adbExe);
        var orderedPorts = livePorts;
        var deadline = Environment.TickCount64 + Math.Max(1000, timeoutMs);

        try
        {
            while (true)
            {
                foreach (var port in orderedPorts)
                {
                    if (!IsPortOpen(port)) continue;

                    ProcessRunner.Run(adbExe, $"connect 127.0.0.1:{port}", 3500);
                    var devices = ProcessRunner.Run(adbExe, "devices", 3500);
                    var match = LoopbackDeviceRegex.Match(devices.StdOut);
                    if (match.Success)
                    {
                        var onlinePort = int.TryParse(match.Groups[1].Value, out var p) ? p : port;
                        return new AdbStatus(true, enabled, adbExe, true, onlinePort,
                            "Guest online over ADB bridge (unrooted shell: /data/data is not accessible; shared Android data folder may be).");
                    }
                }

                if (Environment.TickCount64 >= deadline) break;
                Thread.Sleep(900);
            }

            return new AdbStatus(true, enabled, adbExe, false, orderedPorts[0],
                enabled ? "Bridge enabled, guest not online yet (emulator still starting?)"
                        : "ADB bridge not enabled yet — press Apply to enable it.");
        }
        catch (Exception ex)
        {
            return new AdbStatus(true, enabled, adbExe, false, -1, ex.Message);
        }
    }

    private static (bool Enabled, string Note) EnabledFromRegistry()
    {
        try
        {
            using var common = Registry.CurrentUser.OpenSubKey(GameLoopDetector.GameLoop7CommonSubKey);
            var v = common?.GetValue("AndroidAdbMode");
            return (v is long l && l == 1 || v is int i && i == 1,
                "adb flag read from registry");
        }
        catch
        {
            return (false, "registry unreadable");
        }
    }

    public static bool IsPortOpen(int port)
    {
        try
        {
            using var tcp = new TcpClient();
            var task = tcp.ConnectAsync("127.0.0.1", port);
            return task.Wait(250) && tcp.Connected;
        }
        catch
        {
            return false;
        }
    }

    private static int LocalPortFor()
    {
        foreach (var port in CandidatePorts)
        {
            if (IsPortOpen(port))
                return port;
        }
        return CandidatePorts[0];
    }}
