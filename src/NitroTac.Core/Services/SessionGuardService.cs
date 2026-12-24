using NitroTac.Core.Models;

namespace NitroTac.Core.Services;

public sealed class SessionGuardService : IDisposable
{
    private const string JournalFile = "session_guard_journal.json";
    private readonly object _gate = new();
    private readonly JsonStore _store;
    private CancellationTokenSource? _cts;
    private Task? _monitorTask;
    private BoostOptions? _options;

    public SessionSnapshot? ActiveSnapshot { get; private set; }
    public bool IsRunning => ActiveSnapshot?.IsActive == true;

    public event Action<string>? LogMessage;
    public event Action<bool>? StateChanged;

    public SessionGuardService(JsonStore store) => _store = store;

    public bool HasPendingUnrestoredSession()
    {
        var snap = _store.Load<SessionSnapshot?>(JournalFile, () => null);
        return snap is { IsActive: true, Restored: false };
    }

    public SessionSnapshot? LoadPendingSession() =>
        _store.Load<SessionSnapshot?>(JournalFile, () => null);

    public SessionSnapshot Start(BoostOptions options)
    {
        var logs = new List<string>();
        SessionSnapshot snapshot;
        var alreadyRunning = false;
        var aborted = false;
        bool raiseState;

        lock (_gate)
        {
            if (IsRunning && ActiveSnapshot != null)
            {
                // Starting again while active must not silently ignore new options from the unified Apply.
                var current = ActiveSnapshot;
                if (!SameOptions(_options, options))
                {
                    _options = CloneOptions(options);
                    ApplyNewlyEnabledTweaksLocked(current, options, logs);
                    RestartMonitorLocked(options);
                    logs.Add("Session Guard options updated for the running session.");
                }
                snapshot = current;
                alreadyRunning = true;
                raiseState = false;
            }
            else
            {
                raiseState = true;
                snapshot = null!;

                // Recover any previous session that was never restored (crash / forced exit) before
                // overwriting its journal so the user's original settings are never lost.
                if (HasPendingUnrestoredSession())
                {
                    var recovery = StopAndRestoreCoreLocked();
                    logs.Add($"Recovered pending session before starting a new one. {recovery}");
                    if (HasPendingUnrestoredSession())
                    {
                        logs.Add("Session Guard did not start because the previous session could not be fully restored.");
                        aborted = true;
                    }
                }

                if (!aborted)
                {
                    snapshot = CreateAndApplySnapshotLocked(options, logs);
                    _options = CloneOptions(options);
                    StartMonitorLocked(options);
                }
            }
        }

        foreach (var line in logs) Emit(line);
        if (aborted)
            return LoadPendingSession() ?? new SessionSnapshot { IsActive = false, Restored = false };
        if (raiseState)
            StateChanged?.Invoke(true);
        if (alreadyRunning)
            return snapshot;
        return snapshot;
    }

    private SessionSnapshot CreateAndApplySnapshotLocked(BoostOptions options, List<string> logs)
    {
        var (planGuid, planName) = BoostLabService.GetActivePowerPlan();
        var (mouseParams, mouseSpeed, _) = MouseAndKeymapService.ReadWindowsMouseState();

        var snapshot = new SessionSnapshot
        {
            IsActive = true,
            Restored = false,
            OriginalPowerPlanGuid = planGuid,
            OriginalMouseParams = mouseParams,
            OriginalMouseSpeed = mouseSpeed
        };

        // Persist the original state first so a crash mid-apply can still be rolled back.
        _store.Save(JournalFile, snapshot);
        logs.Add($"Session Guard started (backup plan: {planName}).");

        if (options.SwitchToHighPerfPowerPlan)
        {
            var (targetGuid, targetName, planNote) = ResolvePerformancePlanGuid(options.UseUltimatePerformance, logs);
            if (BoostLabService.SetPowerPlan(targetGuid))
            {
                snapshot.PowerPlanChanged = true;
                snapshot.AppliedTweaks.Add($"Power plan: {targetName}");
                _store.Save(JournalFile, snapshot);
                logs.Add($"Switched power plan to {targetName}.");
            }
            else
            {
                logs.Add($"Power plan unchanged (could not activate {targetName}; it may require admin rights).");
            }
        }

        if (options.DisableMouseAcceleration)
        {
            if (MouseAndKeymapService.SetEnhancePointerPrecision(false))
            {
                snapshot.MouseChanged = true;
                snapshot.AppliedTweaks.Add("Mouse pointer precision: OFF");
                _store.Save(JournalFile, snapshot);
                logs.Add("Disabled Windows Enhance Pointer Precision for uniform mouse aim.");
            }
        }

        if (BoostLabService.SetHighResolutionTimer(true))
        {
            snapshot.TimerChanged = true;
            snapshot.AppliedTweaks.Add("1ms high-resolution Windows timer");
            _store.Save(JournalFile, snapshot);
            logs.Add("Enabled 1ms high-resolution system timer to reduce frame-time jitter.");
        }
        else
        {
            logs.Add("High-resolution system timer was not changed (timeBeginPeriod failed).");
        }

        ActiveSnapshot = snapshot;
        return snapshot;
    }

    private void ApplyNewlyEnabledTweaksLocked(SessionSnapshot snapshot, BoostOptions options, List<string> logs)
    {
        var dirty = false;
        if (options.SwitchToHighPerfPowerPlan && !snapshot.PowerPlanChanged)
        {
            var (targetGuid, targetName, planNote) = ResolvePerformancePlanGuid(options.UseUltimatePerformance, logs);
            if (BoostLabService.SetPowerPlan(targetGuid))
            {
                snapshot.PowerPlanChanged = true;
                snapshot.AppliedTweaks.Add($"Power plan: {targetName}");
                logs.Add($"Switched power plan to {targetName}.");
                dirty = true;
            }
        }
        if (options.DisableMouseAcceleration && !snapshot.MouseChanged &&
            MouseAndKeymapService.SetEnhancePointerPrecision(false))
        {
            snapshot.MouseChanged = true;
            snapshot.AppliedTweaks.Add("Mouse pointer precision: OFF");
            logs.Add("Disabled Windows Enhance Pointer Precision for uniform mouse aim.");
            dirty = true;
        }
        if (!snapshot.TimerChanged && BoostLabService.SetHighResolutionTimer(true))
        {
            snapshot.TimerChanged = true;
            snapshot.AppliedTweaks.Add("1ms high-resolution Windows timer");
            logs.Add("Enabled 1ms high-resolution system timer to reduce frame-time jitter.");
            dirty = true;
        }
        if (dirty) _store.Save(JournalFile, snapshot);
    }

    private void StartMonitorLocked(BoostOptions options)
    {
        CancelMonitorLocked();
        var local = CloneOptions(options);
        var cts = new CancellationTokenSource();
        _cts = cts;
        var token = cts.Token;
        _monitorTask = Task.Run(async () =>
        {
            var interval = TimeSpan.FromSeconds(Math.Clamp(local.PollIntervalSeconds, 2, 15));
            var lastPids = new HashSet<int>();
            var seenErrors = new HashSet<string>();

            while (!token.IsCancellationRequested)
            {
                try
                {
                    var pids = new HashSet<int>();
                    var tuned = BoostLabService.ApplyProcessTuning(local,
                        msg => { if (seenErrors.Add(msg)) Emit(msg); }, pids);
                    if (tuned > 0 && !pids.SetEquals(lastPids))
                    {
                        Emit($"Active session monitor tuned {tuned} GameLoop process(es).");
                        lastPids = pids;
                        seenErrors.Clear();
                    }
                    else if (tuned == 0 && lastPids.Count > 0)
                    {
                        lastPids.Clear();
                        seenErrors.Clear();
                        Emit("GameLoop processes closed — waiting for the next launch.");
                    }
                }
                catch { }

                try { await Task.Delay(interval, token); }
                catch (TaskCanceledException) { break; }
            }
        }, token);
    }

    private void RestartMonitorLocked(BoostOptions options) => StartMonitorLocked(options);

    /// <summary>Stops the monitor loop without disposing a CTS that a still-running task may observe.</summary>
    private void CancelMonitorLocked()
    {
        var cts = _cts;
        var task = _monitorTask;
        _cts = null;
        _monitorTask = null;
        if (cts == null) return;
        try { cts.Cancel(); } catch { }
        if (task == null || task.IsCompleted)
        {
            try { cts.Dispose(); } catch { }
            return;
        }
        try
        {
            if (task.Wait(1500))
            {
                try { cts.Dispose(); } catch { }
            }
            else
            {
                _ = task.ContinueWith(_ => { try { cts.Dispose(); } catch { } }, TaskScheduler.Default);
            }
        }
        catch
        {
            _ = task.ContinueWith(_ => { try { cts.Dispose(); } catch { } }, TaskScheduler.Default);
        }
    }

    public string StopAndRestore()
    {
        string summary;
        lock (_gate)
        {
            CancelMonitorLocked();
            _options = null;
            summary = StopAndRestoreCoreLocked();
        }

        StateChanged?.Invoke(false);
        Emit(summary);
        return summary;
    }

    /// <summary>Core restore routine. Caller must hold _gate. Never raises events.</summary>
    private string StopAndRestoreCoreLocked()
    {
        var snap = ActiveSnapshot ?? _store.Load<SessionSnapshot?>(JournalFile, () => null);
        if (snap == null || snap.Restored)
        {
            ActiveSnapshot = null;
            return "No active session changes needed restoration.";
        }

        var restoredItems = new List<string>();
        var failedItems = new List<string>();

        var touchedPowerPlan = snap.PowerPlanChanged ||
            snap.AppliedTweaks.Any(t => t.StartsWith("Power plan", StringComparison.OrdinalIgnoreCase));
        var touchedMouse = snap.MouseChanged ||
            snap.AppliedTweaks.Any(t => t.StartsWith("Mouse", StringComparison.OrdinalIgnoreCase));
        var touchedTimer = snap.TimerChanged ||
            snap.AppliedTweaks.Any(t => t.Contains("timer", StringComparison.OrdinalIgnoreCase));

        if (touchedPowerPlan && !string.IsNullOrWhiteSpace(snap.OriginalPowerPlanGuid))
        {
            if (BoostLabService.SetPowerPlan(snap.OriginalPowerPlanGuid))
                restoredItems.Add("power plan");
            else
                failedItems.Add("power plan");
        }

        if (touchedMouse && (snap.OriginalMouseParams != null || snap.OriginalMouseSpeed.HasValue))
        {
            if (MouseAndKeymapService.RestoreMouseState(snap.OriginalMouseParams, snap.OriginalMouseSpeed))
                restoredItems.Add("mouse settings");
            else
                failedItems.Add("mouse settings");
        }

        if (touchedTimer)
        {
            if (BoostLabService.SetHighResolutionTimer(false))
                restoredItems.Add("system timer");
            else
                failedItems.Add("system timer");
        }

        snap.RestoreAttempts++;
        if (failedItems.Count == 0)
        {
            snap.IsActive = false;
            snap.Restored = true;
            snap.RestoredAt = DateTimeOffset.UtcNow;
            snap.LastRestoreFailure = null;
        }
        else
        {
            // Keep the journal pending so the failed parts can be restored on the next attempt;
            // marking it restored here would lose the user's original settings forever.
            snap.IsActive = true;
            snap.Restored = false;
            snap.LastRestoreFailure = string.Join(", ", failedItems);
        }
        _store.Save(JournalFile, snap);
        ActiveSnapshot = null;

        var summary = restoredItems.Count > 0
            ? $"Session Guard stopped. Restored: {string.Join(", ", restoredItems)}."
            : "Session Guard stopped cleanly.";
        if (failedItems.Count > 0)
            summary += $" Could not restore: {string.Join(", ", failedItems)}. The pending session record was kept — retry stop/restore to try again.";
        return summary;
    }

    private static (string Guid, string Name, string Note) ResolvePerformancePlanGuid(bool ultimate, List<string> logs)
    {
        var resolved = BoostLabService.ResolvePerformancePlan(ultimate);
        if (!string.IsNullOrWhiteSpace(resolved.Note))
            logs.Add(resolved.Note);
        return resolved;
    }

    private static BoostOptions CloneOptions(BoostOptions o) => new()
    {
        HighProcessPriority = o.HighProcessPriority,
        ApplyCpuAffinity = o.ApplyCpuAffinity,
        ReservedCoresForOs = o.ReservedCoresForOs,
        AffinityMaskOverride = o.AffinityMaskOverride,
        SwitchToHighPerfPowerPlan = o.SwitchToHighPerfPowerPlan,
        UseUltimatePerformance = o.UseUltimatePerformance,
        DisableMouseAcceleration = o.DisableMouseAcceleration,
        ObsFriendlyMode = o.ObsFriendlyMode,
        PriorityLevel = o.PriorityLevel,
        PollIntervalSeconds = o.PollIntervalSeconds
    };

    private static bool SameOptions(BoostOptions? a, BoostOptions b) =>
        a != null &&
        a.HighProcessPriority == b.HighProcessPriority &&
        a.ApplyCpuAffinity == b.ApplyCpuAffinity &&
        a.ReservedCoresForOs == b.ReservedCoresForOs &&
        a.AffinityMaskOverride == b.AffinityMaskOverride &&
        a.SwitchToHighPerfPowerPlan == b.SwitchToHighPerfPowerPlan &&
        a.UseUltimatePerformance == b.UseUltimatePerformance &&
        a.DisableMouseAcceleration == b.DisableMouseAcceleration &&
        a.ObsFriendlyMode == b.ObsFriendlyMode &&
        string.Equals(a.PriorityLevel, b.PriorityLevel, StringComparison.Ordinal) &&
        a.PollIntervalSeconds == b.PollIntervalSeconds;

    private void Emit(string message)
    {
        var line = $"[{DateTime.Now:HH:mm:ss}] {message}";
        LogMessage?.Invoke(line);
    }

    public void Dispose()
    {
        if (IsRunning)
            StopAndRestore();
        lock (_gate)
        {
            CancelMonitorLocked();
        }
    }
}
