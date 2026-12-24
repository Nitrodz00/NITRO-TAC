using System.Collections.Concurrent;

namespace NitroTac.Core.Services;

/// <summary>One recorded diagnostic event.</summary>
public sealed record DiagnosticEntry(DateTimeOffset Timestamp, string Area, string Message);

/// <summary>
/// In-memory diagnostic ring plus an optional append-only file (%APPDATA%\NITRO_TAC\diagnostics.log).
/// Replaces the silent "swallow and forget" culture on user-facing apply/update/ADB/DB paths: every
/// meaningful failure is recorded with an actionable reason, surfaced to the status bar, and included
/// in the "Create log" output. The ring is bounded so it can never grow without limit.
/// </summary>
public static class DiagnosticLogger
{
    public const int RingCapacity = 200;
    public const string LogFileName = "diagnostics.log";

    private static readonly ConcurrentQueue<DiagnosticEntry> Ring = new();

    private static readonly object LogFileLock = new();
    private static string? _logPath;

    /// <summary>Where the diagnostic file lives (defaults to the NITRO_TAC app-data folder).</summary>
    public static string LogPath(string? storeBaseDir = null) =>
        _logPath ??= Path.Combine(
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
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            lock (LogFileLock)
            {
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
