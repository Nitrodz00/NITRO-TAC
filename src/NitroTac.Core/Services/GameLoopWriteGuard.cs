using System.Diagnostics;

namespace NitroTac.Core.Services;

/// <summary>Outcome of the atomic pre-write gate that protects Configs.db from stale overwrites.</summary>
public sealed record GameLoopGateResult(
    bool Ready,
    int RunningProcessCount,
    IReadOnlyList<string> ResidualProcesses,
    bool ServiceRunning,
    bool DbLocked,
    string Note)
{
    public static GameLoopGateResult ReadyNote(string note) =>
        new(true, 0, [], false, false, note);

    public static GameLoopGateResult Blocked(string note, int running, IReadOnlyList<string> residuals,
        bool serviceRunning, bool dbLocked) =>
        new(false, running, residuals, serviceRunning, dbLocked, note);
}

/// <summary>
/// Atomic pre-write gate for GameLoop's Configs.db.
///
/// Root cause this guards against: on GameLoop 7.0.19.x (TAC / GLABox builds) the headless backend
/// (GLABoxHeadless.exe, QMEmulatorService, …) keeps the emulator layer alive after the UI closes and
/// flushes stale settings (e.g. 1080p/90 FPS) into Configs.db-wal seconds after NITRO TAC wrote
/// 2K/120 FPS, so the write silently reverts. The gate therefore:
///   1. detects every GameLoop process (UI, GLABox* TAC backend, emulator, renderer),
///   2. optionally terminates them (gracefully, then force-kill, then the Windows service) and polls
///      until the process table is clean and the service is stopped (bounded),
///   3. verifies the database files are not held by another writer before the SQLite write phase,
///   and reports anything it could not clear so the caller can surface an actionable message instead
///      of a stale silent failure.
/// </summary>
public static class GameLoopWriteGuard
{
    private const int PollIntervalMs = 500;

    /// <summary>GameLoop process names specific to TAC / GLABox builds that are not unique enough to
    /// treat as unambiguous on their own (they must run from a GameLoop folder to be attributed).</summary>
    public static bool IsEmulatorServiceName(string? name) =>
        !string.IsNullOrWhiteSpace(name) &&
        (name.Equals("QMEmulatorService", StringComparison.OrdinalIgnoreCase) ||
         name.Equals("TenioDL", StringComparison.OrdinalIgnoreCase));

    /// <summary>Counts live GameLoop processes (any family, including TAC/GLABox and helper services).</summary>
    public static int CountRunningProcesses() =>
        HardwareTelemetryService.ReadGameLoopProcesses().Count;

    public static IReadOnlyList<string> RunningProcessNames()
    {
        var names = new List<string>();
        var self = Environment.ProcessId;
        foreach (var proc in Process.GetProcesses())
        {
            using (proc)
            {
                try
                {
                    if (proc.Id == self || proc.HasExited) continue;
                    if (GameLoopDetector.IsGameLoopProcessOrUnderPath(proc))
                        names.Add(proc.ProcessName);
                }
                catch
                {
                    // Process vanished between enumeration and inspection; ignore.
                }
            }
        }
        return names.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n).ToList();
    }

    /// <summary>
    /// Runs the full pre-write gate. When <paramref name="closeIfRunning"/> is set and GameLoop is live,
    /// closes it completely (processes + Windows service, with one UAC escalation when needed) and polls
    /// until clean. Afterwards it verifies the database files are not locked by another writer.
    /// Never throws; always returns an actionable result.
    /// </summary>
    public static GameLoopGateResult EnsureReadyForDbWrite(string dbPath, bool closeIfRunning = true, int timeoutMs = 20000)
    {
        var initialNames = RunningProcessNames();
        var service = ServiceIsRunning();
        if (initialNames.Count == 0 && !service)
            return WithDbLockCheck(dbPath, GameLoopGateResult.ReadyNote("GameLoop is not running."));

        if (!closeIfRunning)
        {
            var blockedNote = service && initialNames.Count == 0
                ? "GameLoopService is still running. Configs.db writes were NOT performed — stop the service and retry."
                : $"GameLoop is still running: {string.Join(", ", initialNames)}. Configs.db writes were NOT performed — close GameLoop completely and retry.";
            return GameLoopGateResult.Blocked(blockedNote, initialNames.Count, initialNames, service, DbFilesLocked(dbPath));
        }

        SystemIntegrationService.GameLoopCloseResult closeResult;
        try
        {
            closeResult = SystemIntegrationService.CloseGameLoopAll();
        }
        catch (Exception ex)
        {
            return GameLoopGateResult.Blocked(
                $"GameLoop could not be closed: {ex.Message}. Configs.db writes were NOT performed.",
                initialNames.Count, initialNames, service, DbFilesLocked(dbPath));
        }

        var deadline = Environment.TickCount64 + Math.Max(1000, timeoutMs);
        var lastNames = closeResult.RemainingProcesses;
        service = closeResult.ServiceRunning;
        while (true)
        {
            lastNames = RunningProcessNames();
            service = ServiceIsRunning();
            if (lastNames.Count == 0 && !service) break;
            if (Environment.TickCount64 >= deadline) break;
            Thread.Sleep(PollIntervalMs);
        }

        if (lastNames.Count > 0 || service)
        {
            var note = service && lastNames.Count == 0
                ? "GameLoopService is still running (administrator approval required to stop it). Configs.db writes were NOT performed — approve the UAC prompt and retry."
                : $"GameLoop processes still running after close: {string.Join(", ", lastNames)}. Configs.db writes were NOT performed — close GameLoop completely and retry.";
            return GameLoopGateResult.Blocked(note, lastNames.Count, lastNames, service, DbFilesLocked(dbPath));
        }

        var locked = WithDbLockCheck(dbPath, GameLoopGateResult.ReadyNote("GameLoop fully closed (processes + service)."));
        if (!locked.Ready) return locked;
        // Give the OS a moment to drop handle references held by terminating subsystems before the SQLite
        // write phase starts; a leftover writer is exactly the race this gate exists to eliminate.
        Thread.Sleep(600);
        return WithDbLockCheck(dbPath, GameLoopGateResult.ReadyNote(locked.Note));
    }

    private static GameLoopGateResult WithDbLockCheck(string dbPath, GameLoopGateResult ready)
    {
        if (DbFilesLocked(dbPath))
        {
            return GameLoopGateResult.Blocked(
                "Configs.db is still locked by another process (stale WAL/shm handles). Wait a moment for GameLoop to release it and retry, or close GameLoop completely.",
                ready.RunningProcessCount, ready.ResidualProcesses, ready.ServiceRunning, true);
        }
        return ready;
    }

    /// <summary>True while Configs.db / -wal / -shm cannot be exclusively opened (another writer holds them).</summary>
    public static bool DbFilesLocked(string dbPath)
    {
        if (!File.Exists(dbPath)) return false;
        string[] files =
        [
            dbPath,
            dbPath + "-wal",
            dbPath + "-shm"
        ];
        foreach (var file in files)
        {
            if (!File.Exists(file)) continue;
            try
            {
                using var probe = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                // Exclusive open succeeded → file is not held by another process.
            }
            catch
            {
                return true;
            }
        }
        return false;
    }

    private static bool ServiceIsRunning()
    {
        try
        {
            var result = ProcessRunner.Run("sc.exe", "query GameLoopService", 4000);
            return result.ExitCode == 0 && result.Combined.Contains("RUNNING", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            // sc.exe unavailable — treat as "not confirmed running" and rely on process + lock checks.
            return false;
        }
    }
}
