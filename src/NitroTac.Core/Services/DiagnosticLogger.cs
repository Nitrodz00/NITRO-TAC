using System.Collections.Concurrent;

namespace NitroTac.Core.Services;

/// <summary>One recorded diagnostic event.</summary>
public sealed record DiagnosticEntry(DateTimeOffset Timestamp, string Area, string Message);

/// <summary>
/// In-memory diagnostic ring plus an append-only size-capped file (%APPDATA%\NITRO_TAC\diagnostics.log).
/// Records meaningful failures from apply/update/ADB/DB paths with an actionable reason, surfaces them
/// in the status bar, and includes them in the "Create log" report. Both the in-memory ring and the
/// on-disk file are bounded (the file rotates to diagnostics.log.old at <see cref="MaxLogFileBytes"/>).
/// </summary>
public static class DiagnosticLogger
{
    public const int RingCapacity = 200;
    public const string LogFileName = "diagnostics.log";
    public const long MaxLogFileBytes = 256 * 1024;
    private const string LogFileOldName = "diagnostics.log.old";

    private static readonly ConcurrentQueue<DiagnosticEntry> Ring = new();

    private static readonly object LogFileLock = new();

    /// <summary>Where the diagnostic file lives (defaults to the NITRO_TAC app-data folder).</summary>
    public static string LogPath(string? storeBaseDir = null) =>
        Path.Combine(
            storeBaseDir ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NITRO_TAC"),
            LogFileName);

    /// <summary>Records an event (thread-safe) and appends it to the on-disk log.</summary>
    public static void Log(string area, string message, string? storeBaseDir = null)
    {
        var entry = new DiagnosticEntry(DateTimeOffset.UtcNow, area, message);
        Ring.Enqueue(entry);
        while (Ring.Count > RingCapacity && Ring.TryDequeue(out _))
        {
        }

        try
        {
            var path = LogPath(storeBaseDir);
            var dir = Path.GetDirectoryName(path)!;
            Directory.CreateDirectory(dir);
            lock (LogFileLock)
            {
                var info = new FileInfo(path);
                if (info.Exists && info.Length >= MaxLogFileBytes)
                {
                    var oldPath = Path.Combine(dir, LogFileOldName);
                    try { File.Move(path, oldPath, overwrite: true); }
                    catch { try { File.Delete(path); } catch { } }
                }
                File.AppendAllText(path, $"{entry.Timestamp:u}  [{area}]  {message}" + Environment.NewLine);
            }
        }
        catch
        {
            // Diagnostics must never take down the caller; the in-memory ring still has the entry.
        }
    }

    /// <summary>Most-recent-first copy of the ring (bounded by <see cref="RingCapacity"/>).</summary>
    public static IReadOnlyList<DiagnosticEntry> Recent(int maxCount = 100)
    {
        var all = Ring.ToArray();
        return all.TakeLast(Math.Max(0, maxCount)).Reverse().ToList();
    }

    /// <summary>Clears the in-memory ring (used by tests).</summary>
    public static void Clear()
    {
        while (Ring.TryDequeue(out _))
        {
        }
    }

    /// <summary>Plain-text dump for the "Create log" output.</summary>
    public static string FormatForReport(int maxEntries = 100)
    {
        var entries = Recent(maxEntries);
        if (entries.Count == 0) return "No diagnostic events recorded this session.";
        return string.Join(Environment.NewLine,
            entries.Select(e => $"[{e.Timestamp:u}] [{e.Area}] {e.Message}"));
    }
}
