using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace NitroTac.Core.Services;

public static class SystemIntegrationService
{
    private const string RunSubKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string GuardRunValueName = "NitroTacSessionGuard";

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string dmDeviceName;
        public short dmSpecVersion;
        public short dmDriverVersion;
        public short dmSize;
        public short dmDriverExtra;
        public int dmFields;
        public int dmPositionX;
        public int dmPositionY;
        public int dmDisplayOrientation;
        public int dmDisplayFixedOutput;
        public short dmColor;
        public short dmDuplex;
        public short dmYResolution;
        public short dmTTOption;
        public short dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel;
        public int dmPelsWidth;
        public int dmPelsHeight;
        public int dmDisplayFlags;
        public int dmDisplayFrequency;
        public int dmICMMethod;
        public int dmICMIntent;
        public int dmMediaType;
        public int dmDitherType;
        public int dmReserved1;
        public int dmReserved2;
        public int dmPanningWidth;
        public int dmPanningHeight;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "EnumDisplaySettingsW")]
    private static extern bool EnumDisplaySettings(string? deviceName, int modeNum, ref DEVMODE devMode);

    public static (int Width, int Height, int RefreshHz) GetMonitorDisplayMode()
    {
        try
        {
            var dm = new DEVMODE { dmSize = (short)Marshal.SizeOf<DEVMODE>() };
            if (EnumDisplaySettings(null, -1, ref dm))
                return (dm.dmPelsWidth, dm.dmPelsHeight, dm.dmDisplayFrequency);
        }
        catch { }
        return (1920, 1080, 60);
    }

    public static long ParseLogicalCpuSpec(string? spec, int totalCores)
    {
        if (string.IsNullOrWhiteSpace(spec))
            return 0;

        long mask = 0;
        var maxIndex = Math.Min(62, Math.Max(0, totalCores - 1));
        foreach (var rawPart in spec.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var dash = rawPart.IndexOf('-');
            if (dash > 0)
            {
                if (int.TryParse(rawPart[..dash].Trim(), out var start) &&
                    int.TryParse(rawPart[(dash + 1)..].Trim(), out var end))
                {
                    var lo = Math.Clamp(Math.Min(start, end), 0, maxIndex);
                    var hi = Math.Clamp(Math.Max(start, end), 0, maxIndex);
                    for (int i = lo; i <= hi; i++)
                        mask |= (1L << i);
                }
            }
            else if (int.TryParse(rawPart, out var single) && single >= 0 && single <= maxIndex)
            {
                mask |= (1L << single);
            }
        }
        return mask;
    }

    public static bool IsGuardAutostartEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunSubKey, false);
            return key?.GetValue(GuardRunValueName) is string s && !string.IsNullOrWhiteSpace(s);
        }
        catch { return false; }
    }

    public static (bool Ok, string Message) SetGuardAutostart(bool enable, string exePath)
    {
        if (enable && string.IsNullOrWhiteSpace(exePath))
            return (false, "Startup setting failed: application path is unknown.");
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunSubKey);
            if (enable)
            {
                var safeExe = exePath.Trim().Replace("\"", string.Empty);
                key.SetValue(GuardRunValueName, $"\"{safeExe}\" --tray");
                return (true, "Session Guard will start minimized with Windows.");
            }
            key.DeleteValue(GuardRunValueName, throwOnMissingValue: false);
            return (true, "Removed Session Guard from Windows sign-in.");
        }
        catch (Exception ex)
        {
            return (false, $"Startup setting failed: {ex.Message}");
        }
    }

    private static string AutoStartBackupPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "NITRO_TAC", "gameloop_autostart_backup.json");

    public static (bool Ok, string Message) SetGameLoopAutoStartBlocked(bool block)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunSubKey, writable: true);
            if (key == null) return (false, "Could not open HKCU Run key.");

            if (block)
            {
                var backup = LoadAutoStartBackup();
                int removed = 0;
                foreach (var name in key.GetValueNames().ToList())
                {
                    if (!IsGameLoopRunEntry(name)) continue;
                    var value = key.GetValue(name) as string;
                    if (value != null)
                    {
                        backup[name] = value;
                        key.DeleteValue(name, throwOnMissingValue: false);
                        removed++;
                    }
                }
                if (removed > 0) SaveAutoStartBackup(backup);
                return (true, removed > 0
                    ? $"Removed {removed} GameLoop auto-start entry(ies) (backup saved — can be restored)."
                    : "GameLoop auto-start is already blocked / clean.");
            }

            var saved = LoadAutoStartBackup();
            var hadBackup = File.Exists(AutoStartBackupPath);
            int restored = 0;
            foreach (var (name, value) in saved)
            {
                if (!IsGameLoopRunEntry(name)) continue;
                if (key.GetValue(name) == null)
                {
                    key.SetValue(name, value, RegistryValueKind.String);
                    restored++;
                }
            }
            // The backup file is always cleared once processed; otherwise "blocked" state would stay stale forever.
            if (hadBackup) File.Delete(AutoStartBackupPath);
            return (true, restored > 0
                ? $"Restored {restored} GameLoop auto-start entry(ies)."
                : "No backed-up GameLoop auto-start entries to restore.");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    private static bool IsGameLoopRunEntry(string name) =>
        name.Contains("GameLoop", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("TxGame", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("AndroidEmulator", StringComparison.OrdinalIgnoreCase);

    private static Dictionary<string, string> LoadAutoStartBackup()
    {
        try
        {
            if (!File.Exists(AutoStartBackupPath)) return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var parsed = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(AutoStartBackupPath));
            return parsed == null
                ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, string>(parsed, StringComparer.OrdinalIgnoreCase);
        }
        catch
        {
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
    }

    private static void SaveAutoStartBackup(Dictionary<string, string> backup)
    {
        var dir = Path.GetDirectoryName(AutoStartBackupPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(AutoStartBackupPath, System.Text.Json.JsonSerializer.Serialize(backup));
    }

    public static bool IsAdministrator()
    {
        try
        {
            using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
            var principal = new System.Security.Principal.WindowsPrincipal(identity);
            return principal.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
        }
        catch { return false; }
    }

    public static bool IsGameLoopAutoStartBlocked()
    {
        try
        {
            if (!File.Exists(AutoStartBackupPath)) return false;
            return LoadAutoStartBackup().Count > 0;
        }
        catch { return false; }
    }

    public static bool OpenWindowsUri(string uri)
    {
        try
        {
            Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
            return true;
        }
        catch { return false; }
    }

    private static bool IsValidShortcutName(string? shortcutName)
    {
        if (string.IsNullOrWhiteSpace(shortcutName)) return false;
        var name = shortcutName.Trim();
        return name.Length <= 80 &&
               name != "." && name != ".." &&
               !name.Contains("..", StringComparison.Ordinal) &&
               name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 &&
               !name.Contains('/') && !name.Contains('\\');
    }

    public static (bool Ok, string Message) CreateDesktopShortcut(string shortcutName, string targetExe, string args = "",
        string? iconPath = null, string? description = null)
    {
        if (!IsValidShortcutName(shortcutName))
            return (false, "Shortcut failed: invalid shortcut name.");
        try
        {
            shortcutName = shortcutName.Trim();
            var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            var lnkPath = Path.Combine(desktop, $"{shortcutName}.lnk");
            var type = Type.GetTypeFromProgID("WScript.Shell");
            if (type == null) return (false, "Windows Script Host unavailable.");

            dynamic? shell = Activator.CreateInstance(type);
            if (shell == null) return (false, "Could not create shell helper.");
            dynamic shortcut = shell.CreateShortcut(lnkPath);
            shortcut.TargetPath = targetExe;
            shortcut.Arguments = args;
            shortcut.WorkingDirectory = Path.GetDirectoryName(targetExe) ?? Environment.CurrentDirectory;
            shortcut.Description = description ?? $"Launched via NITRO TAC";
            shortcut.IconLocation = !string.IsNullOrWhiteSpace(iconPath) && File.Exists(iconPath)
                ? $"{iconPath},0"
                : $"{targetExe},0";
            shortcut.Save();
            return (true, $"Created shortcut: {shortcutName}.lnk");
        }
        catch (Exception ex)
        {
            return (false, $"Shortcut failed: {ex.Message}");
        }
    }

    public sealed record GameLoopCloseResult(
        int Closed,
        IReadOnlyList<string> RemainingProcesses,
        bool ServiceRunning,
        bool ElevationAttempted,
        string Message);

    /// <summary>
    /// ELEVATION BOUNDARY (MEDIUM-03 hygiene): everything below this marker performs admin-only work
    /// — stopping the SYSTEM-owned GameLoopService Windows service, force-killing SYSTEM processes,
    /// and one UAC-escalated helper invocation. The app runs fully elevated (requireAdministrator),
    /// so these calls normally succeed without a prompt; the UAC path is the fallback for the rare
    /// non-admin dev/test launch. Read-only telemetry above this line requires no elevation.
    /// </summary>
    private static bool IsGameLoopProcessName(string name) => GameLoopDetector.IsGameLoopProcessName(name);

    private static bool IsUnderGameLoopPath(string? path) => GameLoopDetector.IsUnderGameLoopPath(path);

    private static List<Process> FindGameLoopProcesses()
    {
        var result = new List<Process>();
        var selfPid = Environment.ProcessId;
        foreach (var proc in Process.GetProcesses())
        {
            bool include = false;
            try
            {
                if (proc.Id == selfPid || proc.HasExited) { proc.Dispose(); continue; }
                include = GameLoopDetector.IsGameLoopProcessOrUnderPath(proc);
            }
            catch { }
            if (include) result.Add(proc);
            else proc.Dispose();
        }
        return result;
    }

    private static int RunHidden(string fileName, string arguments, int timeoutMs, out string output)
    {
        var result = ProcessRunner.Run(fileName, arguments, timeoutMs);
        output = result.Combined;
        return result.TimedOut ? -2 : result.ExitCode;
    }

    private static bool IsServiceRunning()
    {
        var code = RunHidden("sc.exe", "query GameLoopService", 4000, out var output);
        return code == 0 && output.Contains("RUNNING", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Hidden worker mode invoked (elevated) by NITRO TAC itself so no console window is ever shown.</summary>
    public const string ElevatedCleanupArg = "--elevated-cleanup";

    private static bool StopGameLoopServiceWithRetry()
    {
        if (!IsServiceRunning()) return true;
        RunHidden("sc.exe", "stop GameLoopService", 8000, out _);
        for (int i = 0; i < 15; i++)
        {
            if (!IsServiceRunning()) return true;
            Thread.Sleep(400);
        }
        return !IsServiceRunning();
    }

    /// <summary>
    /// Entry point for the elevated helper process (`NitroTac.exe --elevated-cleanup`).
    /// Stops GameLoopService, force-kills every remaining GameLoop process, then verifies both.
    /// </summary>
    public static bool RunElevatedCleanupWorker()
    {
        var serviceStopped = StopGameLoopServiceWithRetry();

        for (int pass = 0; pass < 3; pass++)
        {
            var procs = FindGameLoopProcesses();
            if (procs.Count == 0) break;
            foreach (var proc in procs)
            {
                try
                {
                    if (!proc.HasExited)
                    {
                        proc.Kill(entireProcessTree: false);
                        proc.WaitForExit(1500);
                    }
                }
                catch { }
                finally
                {
                    try { proc.Dispose(); } catch { }
                }
            }
            Thread.Sleep(400);
        }

        if (!serviceStopped)
            serviceStopped = StopGameLoopServiceWithRetry();

        var leftover = FindGameLoopProcesses();
        bool clean = leftover.Count == 0;
        foreach (var proc in leftover) { try { proc.Dispose(); } catch { } }
        return serviceStopped && clean;
    }

    private static bool RunElevatedCleanup()
    {
        try
        {
            var exe = Environment.ProcessPath;
            ProcessStartInfo psi;

            if (!string.IsNullOrWhiteSpace(exe) &&
                Path.GetFileName(exe).Equals("NitroTac.exe", StringComparison.OrdinalIgnoreCase))
            {
                // WinExe elevated helper: no console/PowerShell window appears, only the UAC prompt.
                psi = new ProcessStartInfo(exe)
                {
                    UseShellExecute = true,
                    Verb = "runas",
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                psi.ArgumentList.Add(ElevatedCleanupArg);
            }
            else
            {
                // Development fallback when running via `dotnet run` (no NitroTac.exe to elevate).
                var script =
                    "Stop-Service -Name 'GameLoopService' -Force -ErrorAction SilentlyContinue; " +
                    "Start-Sleep -Milliseconds 400; " +
                    "Get-Process -ErrorAction SilentlyContinue | Where-Object { ($_.ProcessName -notmatch '^(NitroTac|dotnet)$') -and (" +
                    "$_.ProcessName -match '^(GameLoop|GLABox|GameService_x86_global)' " +
                    "-or ($_.Path -and ($_.Path -like '*\\GameLoop\\*' -or $_.Path -like '*\\GameLoopData\\*' -or $_.Path -like '*\\TxGameAssistant\\*'))) " +
                    "} | Stop-Process -Force -ErrorAction SilentlyContinue";
                psi = new ProcessStartInfo("powershell.exe")
                {
                    UseShellExecute = true,
                    Verb = "runas",
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                psi.ArgumentList.Add("-NoProfile");
                psi.ArgumentList.Add("-ExecutionPolicy");
                psi.ArgumentList.Add("Bypass");
                psi.ArgumentList.Add("-Command");
                psi.ArgumentList.Add(script);
            }

            using var p = Process.Start(psi);
            if (p == null) return false;
            if (!p.WaitForExit(20000))
            {
                try { p.Kill(); } catch { }
                return false;
            }
            return p.ExitCode == 0;
        }
        catch
        {
            // Win32Exception = user cancelled the UAC prompt.
            return false;
        }
    }

    /// <summary>Builds a result from the current residual state (used by the pre-write gate when the caller declined to close).</summary>
    public static GameLoopCloseResult FromRemainder(IReadOnlyList<string> remainingProcesses, bool serviceRunning, string message) =>
        new(0, remainingProcesses, serviceRunning, false, message);

    /// <summary>
    /// Fully closes GameLoop: UI processes gracefully first, then helpers (GLABox*, VBox/ADB under
    /// GameLoop folders), stops the GameLoopService Windows service and finally uses one UAC prompt
    /// if SYSTEM-owned leftovers remain. Never touches non-GameLoop processes.
    /// </summary>
    public static GameLoopCloseResult CloseGameLoopAll(bool force = false)
    {
        var initial = FindGameLoopProcesses();
        int initialCount = initial.Count;

        // 1. Graceful close for processes that own a window.
        foreach (var proc in initial)
        {
            try
            {
                if (proc.HasExited) continue;
                if (!force && proc.MainWindowHandle != IntPtr.Zero && proc.CloseMainWindow())
                    proc.WaitForExit(1200);
            }
            catch { }
        }

        // 2. Force-kill remaining user-session processes.
        foreach (var proc in initial)
        {
            try
            {
                if (proc.HasExited) continue;
                proc.Kill(entireProcessTree: false);
                proc.WaitForExit(1500);
            }
            catch { }
            finally { proc.Dispose(); }
        }

        // 3. Stop the GameLoopService Windows service (SYSTEM-owned; needs admin).
        bool serviceRunning = IsServiceRunning();
        bool serviceStopped = !serviceRunning;
        if (serviceRunning && IsAdministrator())
            serviceStopped = StopGameLoopServiceWithRetry();

        // 4. Rescan; escalate once via UAC if service or SYSTEM processes remain.
        var remaining = FindGameLoopProcesses();
        bool elevationAttempted = false;
        if ((!serviceStopped || remaining.Count > 0) && !IsAdministrator())
        {
            elevationAttempted = true;
            foreach (var proc in remaining)
            {
                try { proc.Dispose(); } catch { }
            }
            RunElevatedCleanup();
            Thread.Sleep(900);
            serviceStopped = !IsServiceRunning();
            remaining = FindGameLoopProcesses();
        }

        var remainingNames = remaining
            .Select(p =>
            {
                var n = "unknown";
                try { n = p.ProcessName; } catch { }
                try { p.Dispose(); } catch { }
                return n;
            })
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
            .ToList();
        int remainingCount = remaining.Count;
        int closed = Math.Max(0, initialCount - remainingCount);

        string message;
        if (remainingNames.Count == 0 && serviceStopped)
        {
            message = closed > 0
                ? $"Closed {closed} GameLoop process(es) and stopped GameLoopService. Nothing GameLoop-related is left running."
                : "GameLoop is already fully closed (no processes or service running).";
        }
        else if (remainingNames.Count > 0)
        {
            message = $"Closed {closed} process(es), but still running: {string.Join(", ", remainingNames)}." +
                      (elevationAttempted ? " The Windows administrator (UAC) prompt was cancelled or incomplete — click Close GameLoop again and approve it." : "");
        }
        else
        {
            message = "GameLoop processes were closed, but GameLoopService is still running (administrator approval is required to stop a Windows service).";
        }

        return new GameLoopCloseResult(closed, remainingNames, !serviceStopped, elevationAttempted, message);
    }

    /// <summary>
    /// Backwards-compatible wrapper: closes GameLoop processes and attempts to stop GameLoopService.
    /// </summary>
    public static int CloseGameLoopProcesses(bool force = false) => CloseGameLoopAll(force).Closed;

    public static bool RemoveDesktopShortcut(string shortcutName)
    {
        if (!IsValidShortcutName(shortcutName)) return false;
        try
        {
            var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            var lnkPath = Path.Combine(desktop, $"{shortcutName.Trim()}.lnk");
            if (File.Exists(lnkPath))
            {
                File.Delete(lnkPath);
                return true;
            }
            return false;
        }
        catch { return false; }
    }

    public static int TuneBackgroundAppPriority(string processName, ProcessPriorityClass priority)
    {
        int count = 0;
        try
        {
            foreach (var p in Process.GetProcessesByName(processName))
            {
                using (p)
                {
                    try { p.PriorityClass = priority; count++; } catch { }
                }
            }
        }
        catch { }
        return count;
    }

    public static string ReadRegistryDwordFlag(string subKey, string valueName, string onLabel = "On", string offLabel = "Off")
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(subKey, false);
            if (key == null) return offLabel;
            var val = key.GetValue(valueName);
            return val switch
            {
                int i => i == 1 ? onLabel : offLabel,
                long l => l == 1 ? onLabel : offLabel,
                string s when long.TryParse(s, out var p) => p == 1 ? onLabel : offLabel,
                _ => offLabel
            };
        }
        catch { return "Unknown"; }
    }

    public static int CountHighPerfGpuPreferences()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\DirectX\UserGpuPreferences", false);
            if (key == null) return 0;
            int count = 0;
            foreach (var name in key.GetValueNames())
            {
                if ((name.Contains("GameLoop", StringComparison.OrdinalIgnoreCase) ||
                     name.Contains("AndroidEmulator", StringComparison.OrdinalIgnoreCase) ||
                     name.Contains("aow_exe", StringComparison.OrdinalIgnoreCase) ||
                     name.Contains("TxGame", StringComparison.OrdinalIgnoreCase)) &&
                    key.GetValue(name)?.ToString()?.Contains("GpuPreference=2", StringComparison.OrdinalIgnoreCase) == true)
                {
                    count++;
                }
            }
            return count;
        }
        catch { return 0; }
    }

    public static bool CheckFirewallPublicEnabled()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(
                @"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\PublicProfile", false);
            if (key?.GetValue("EnableFirewall") is int i) return i == 1;
            return false;
        }
        catch { return false; }
    }

    /// <summary>
    /// Enables the Windows Firewall Public profile if it is off. NITRO TAC never disables
    /// Windows Firewall — disabling a system security feature is not a performance tweak.
    /// Requires administrator rights (HKLM write) and verifies by reading the value back.
    /// </summary>
    public static (bool Ok, string Message) SetFirewallPublicEnabled(bool enable)
    {
        if (!enable)
            return (false, "NITRO TAC never disables Windows Firewall (security safeguard). Change it manually in Windows Security if you really need to.");
        if (CheckFirewallPublicEnabled())
            return (true, "Windows Firewall Public profile is already enabled.");
        if (!IsAdministrator())
            return (false, "Administrator rights are required to change Windows Firewall. Run NITRO TAC as administrator.");
        try
        {
            using (var key = Registry.LocalMachine.OpenSubKey(
                @"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\PublicProfile", writable: true))
            {
                if (key == null) return (false, "Could not open Windows Firewall policy key.");
                key.SetValue("EnableFirewall", 1, RegistryValueKind.DWord);
            }
            return CheckFirewallPublicEnabled()
                ? (true, "Windows Firewall Public profile enabled.")
                : (false, "Firewall setting could not be verified.");
        }
        catch (Exception ex)
        {
            return (false, $"Firewall change failed: {ex.Message}");
        }
    }
}
