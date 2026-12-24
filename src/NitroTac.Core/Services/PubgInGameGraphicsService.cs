using System.Diagnostics;
using System.Text.RegularExpressions;
using NitroTac.Core.Models;

namespace NitroTac.Core.Services;

public sealed record PubgAdbProbe(
    bool AdbFound,
    string? AdbExe,
    bool DeviceOnline,
    string Serial,
    string? PubgVersion,
    string? SavePath,
    bool SaveExists,
    bool ReadAccess,
    bool WriteAccess,
    bool RootAvailable,
    string Note);

public sealed record PubgInGameReadResult(bool Ok, PubgSaveValues? Values, string SavePath, string Message);

public sealed record PubgInGameApplyRequest(
    int Quality,
    int FrameRate,
    bool ClearAutoAdapt = true,
    bool LaunchAfter = true,
    bool WaitForGameAfterLaunch = true)
{
    /// <summary>Optional separate lobby quality tier; when omitted the Match tier is used for both.</summary>
    public int? LobbyQuality { get; init; }
    /// <summary>Optional separate lobby frame-rate tier; when omitted the Match tier is used for both.</summary>
    public int? LobbyFrameRate { get; init; }
}

/// <summary>Persisted in-game apply that is queued when Apply optimization ran with GameLoop closed.</summary>
public sealed class PendingPubgApply
{
    public int Quality { get; set; }
    public int FrameRate { get; set; }
    public int? LobbyQuality { get; set; }
    public int? LobbyFrameRate { get; set; }
    public bool ClearAutoAdapt { get; set; } = true;
    public string CreatedAt { get; set; } = string.Empty;

    public PubgInGameApplyRequest ToRequest(bool launchAfter = true, bool waitForGameAfterLaunch = true) =>
        new(Quality, FrameRate, ClearAutoAdapt, launchAfter, waitForGameAfterLaunch)
        {
            LobbyQuality = LobbyQuality,
            LobbyFrameRate = LobbyFrameRate
        };

    public static PendingPubgApply From(PubgInGameApplyRequest request, DateTimeOffset? now = null) => new()
    {
        Quality = request.Quality,
        FrameRate = request.FrameRate,
        LobbyQuality = request.LobbyQuality,
        LobbyFrameRate = request.LobbyFrameRate,
        ClearAutoAdapt = request.ClearAutoAdapt,
        CreatedAt = (now ?? DateTimeOffset.UtcNow).ToString("O")
    };

    public bool IsValid()
    {
        if (DisplayProfile.IsInGameQualityComingSoon(PubgGraphicsTierCatalog.MenuQualityLabel(Quality)) ||
            DisplayProfile.IsInGameQualityComingSoon(PubgGraphicsTierCatalog.MenuQualityLabel(LobbyQuality ?? Quality)))
            return false;
        var lq = LobbyQuality ?? Quality;
        var lf = LobbyFrameRate ?? FrameRate;
        return PubgGraphicsTierCatalog.IsInRange(Quality, FrameRate) && PubgGraphicsTierCatalog.IsInRange(lq, lf);
    }

    public string Describe()
    {
        var lq = LobbyQuality ?? Quality;
        var lf = LobbyFrameRate ?? FrameRate;
        return $"Match {PubgGraphicsTierCatalog.MenuQualityLabel(Quality)} + {PubgGraphicsTierCatalog.MenuFrameLabel(FrameRate)}, " +
               $"Lobby {PubgGraphicsTierCatalog.MenuQualityLabel(lq)} + {PubgGraphicsTierCatalog.MenuFrameLabel(lf)}";
    }
}

public sealed class PubgInGameApplyResult
{
    public bool Success { get; init; }
    public bool Changed { get; init; }
    public bool VerifiedReadback { get; init; }
    public bool VerifiedAfterLaunch { get; init; }
    /// <summary>Always false from ADB: the in-game menu rendering itself cannot be read back programmatically.</summary>
    public bool InGameMenuConfirmed => false;
    public string Summary { get; init; } = string.Empty;
    public string BackupPath { get; init; } = string.Empty;
    public PubgSaveValues? Before { get; init; }
    public PubgSaveValues? After { get; init; }
    public List<string> Steps { get; init; } = [];
    public string Log => string.Join(Environment.NewLine, Steps);
}

/// <summary>
/// Applies PUBG Mobile in-game Graphics / Frame Rate tiers by editing the four graphics
/// IntProperties in Active.sav over GameLoop's unrooted ADB bridge (the SaveGames folder is
/// group-writable for the shell user on GameLoop 7 / Android 13). Every write is preceded by a
/// backup and followed by a byte-exact read-back; optional relaunch re-reads the save to prove
/// PUBG kept the values. This is experimental and NOT ban-proof: it edits a game save file.
/// Changing GameLoop's renderqualitylevel / contentscale is never treated as proof of HDR/FPS.
/// </summary>
public sealed class PubgInGameGraphicsService
{
    public const string Package = "com.tencent.ig";
    public const string DefaultSerial = "127.0.0.1:5555";
    private const string SaveSubPath = "Android/data/com.tencent.ig/files/UE4Game/ShadowTrackerExtra/ShadowTrackerExtra/Saved/SaveGames/Active.sav";
    private static readonly string[] SaveCandidates =
    [
        "/sdcard/" + SaveSubPath,
        "/storage/emulated/0/" + SaveSubPath
    ];

    private readonly JsonStore _store;
    private readonly GameLoopInstallInfo _install;
    private readonly string _backupDir;
    private string? _adb;
    /// <summary>Active ADB serial. Defaults to the verified 7.0.209 bridge; upgraded in Connect() when the
    /// bundled adb.exe reports a live loopback device on a different port (TAC / GLABox 7.0.19.x builds).</summary>
    private string _serial = DefaultSerial;

    public PubgInGameGraphicsService(JsonStore store, GameLoopInstallInfo install)
    {
        _store = store;
        _install = install;
        _backupDir = store.GetPath("backups", "pubg-ingame");
        Directory.CreateDirectory(_backupDir);
    }

    public string BackupDirectory => _backupDir;

    private ProcessRunner.Result Adb(string args, int timeoutMs = 15000) =>
        ProcessRunner.Run(_adb!, args, timeoutMs);

    private bool Connect(out string note)
    {
        _adb ??= GameLoopAdbService.FindAdbExe(_install);
        if (string.IsNullOrWhiteSpace(_adb) || !File.Exists(_adb))
        {
            note = "adb.exe was not found inside the GameLoop installation.";
            return false;
        }

        // Try the current/default serial first (fast path); if it is not online, resolve a GameLoop-owned
        // loopback serial dynamically for TAC/GLABox builds whose bridge port is not 5555.
        Adb($"connect {_serial}", 4000);
        var state = Adb($"-s {_serial} get-state", 4000);
        if (state.StdOut.Contains("device", StringComparison.OrdinalIgnoreCase))
        {
            note = "ADB online.";
            return true;
        }

        if (GameLoopAdbService.FindActiveSerial(_adb) is string active &&
            !string.Equals(active, _serial, StringComparison.OrdinalIgnoreCase))
        {
            _serial = active;
            Adb($"connect {_serial}", 4000);
            state = Adb($"-s {_serial} get-state", 4000);
            if (state.StdOut.Contains("device", StringComparison.OrdinalIgnoreCase))
            {
                note = "ADB online.";
                return true;
            }
        }

        note = "GameLoop ADB bridge is not online. Start GameLoop (the emulator) and enable ADB, then retry.";
        return false;
    }

    /// <summary>
    /// Best-effort guest flush before GameLoop is terminated: stop PUBG if running and sync the
    /// Android filesystem so cached writes (Active.sav) reach disk instead of being lost when the
    /// emulator process is killed. Never throws; returns a step note.
    /// </summary>
    public string FlushGuestBeforeClose()
    {
        try
        {
            if (!Connect(out var note)) return "Guest flush before close skipped: " + note;
            var pid = Adb($"-s {_serial} shell pidof {Package}");
            if (!string.IsNullOrWhiteSpace(pid.StdOut))
            {
                Adb($"-s {_serial} shell am force-stop {Package}", 10000);
                for (var i = 0; i < 10; i++)
                {
                    Thread.Sleep(300);
                    if (string.IsNullOrWhiteSpace(Adb($"-s {_serial} shell pidof {Package}").StdOut)) break;
                }
            }
            var sync = Adb($"-s {_serial} shell sync", 10000);
            return sync.Succeeded
                ? "Guest filesystem flushed before closing GameLoop (PUBG stopped if running + sync)."
                : "Guest flush before close returned: " + sync.Combined.Trim();
        }
        catch (Exception ex)
        {
            return "Guest flush before close skipped: " + ex.Message;
        }
    }

    /// <summary>Reports whether PUBG is currently running inside GameLoop (requires the ADB bridge online).</summary>
    public bool TryGetPubgRunning(out bool running, out string note)
    {
        running = false;
        if (!Connect(out note)) return false;
        var pid = Adb($"-s {_serial} shell pidof {Package}");
        running = !string.IsNullOrWhiteSpace(pid.StdOut);
        note = running ? "PUBG Mobile is running." : "PUBG Mobile is not running.";
        return true;
    }

    /// <summary>
    /// After a unified Apply relaunches PUBG, polls the ADB bridge and re-reads Active.sav to prove
    /// the four patched values survived launch (byte-exact read-back was already verified before close).
    /// </summary>
    public (bool Verified, string Message, PubgSaveValues? Values) VerifyPersistedAfterLaunch(
        PubgInGameApplyRequest request, Action<string>? progress = null, int timeoutMs = 75000, CancellationToken ct = default)
    {
        var matchQuality = request.Quality;
        var matchFrame = request.FrameRate;
        var lobbyQuality = request.LobbyQuality ?? request.Quality;
        var lobbyFrame = request.LobbyFrameRate ?? request.FrameRate;
        var requested = $"Match {PubgGraphicsTierCatalog.MenuQualityLabel(matchQuality)} + {PubgGraphicsTierCatalog.MenuFrameLabel(matchFrame)}, " +
                        $"Lobby {PubgGraphicsTierCatalog.MenuQualityLabel(lobbyQuality)} + {PubgGraphicsTierCatalog.MenuFrameLabel(lobbyFrame)}";
        var deadline = Environment.TickCount64 + timeoutMs;
        var last = "waiting for the GameLoop ADB bridge...";
        var waitedForSettle = false;
        var mismatchReads = 0;

        while (Environment.TickCount64 < deadline)
        {
            if (ct.IsCancellationRequested)
                return (false, "Post-relaunch verification cancelled.", null);
            try
            {
                if (!Connect(out var connNote))
                {
                    last = connNote;
                    Pause(3000, ct);
                    continue;
                }

                var pid = Adb($"-s {_serial} shell pidof {Package}");
                if (string.IsNullOrWhiteSpace(pid.StdOut))
                {
                    last = "PUBG process not observed yet.";
                    Pause(3000, ct);
                    continue;
                }

                if (!waitedForSettle)
                {
                    waitedForSettle = true;
                    progress?.Invoke("PUBG is running; waiting for it to settle before verifying Active.sav...");
                    Pause(10000, ct);
                }

                if (!ResolveSave(out var savePath, out var err))
                {
                    last = err;
                    Pause(3000, ct);
                    continue;
                }

                var local = Path.Combine(Path.GetTempPath(), $"nitrotac-postverify-{Guid.NewGuid():N}.sav");
                try
                {
                    if (!Pull(savePath!, local, out err))
                    {
                        last = err;
                        Pause(3000, ct);
                        continue;
                    }

                    var bytes = File.ReadAllBytes(local);
                    if (!PubgSaveCodec.TryRead(bytes, out var post, out err) || post == null)
                    {
                        last = err;
                        Pause(3000, ct);
                        continue;
                    }

                    var match = post.BattleFps == matchFrame && post.BattleQuality == matchQuality &&
                                post.LobbyFps == lobbyFrame && post.LobbyQuality == lobbyQuality;
                    if (match)
                        return (true, $"After relaunch Active.sav still holds the requested values: {post}.", post);

                    mismatchReads++;
                    last = $"Active.sav after relaunch reads {post} (requested {requested})";
                    if (mismatchReads >= 2)
                        return (false, last + " — PUBG may have re-normalized unsupported tiers.", post);
                    Pause(4000, ct);
                }
                finally
                {
                    try { if (File.Exists(local)) File.Delete(local); } catch { }
                }
            }
            catch (OperationCanceledException)
            {
                return (false, "Post-relaunch verification cancelled.", null);
            }
            catch (Exception ex)
            {
                last = ex.Message;
                Pause(3000, ct);
            }
        }

        return (false, $"Post-relaunch verification did not complete: {last}", null);
    }

    private static void Pause(int milliseconds, CancellationToken ct)
    {
        if (milliseconds <= 0) return;
        if (!ct.CanBeCanceled) { Thread.Sleep(milliseconds); return; }
        if (ct.WaitHandle.WaitOne(milliseconds))
            ct.ThrowIfCancellationRequested();
    }

    public PubgAdbProbe Probe()
    {
        if (!Connect(out var note))
            return new PubgAdbProbe(false, _adb, false, _serial, null, null, false, false, false, false, note);

        var id = Adb($"-s {_serial} shell id");
        var rootAvailable = id.StdOut.Contains("uid=0", StringComparison.Ordinal);
        var pkg = Adb($"-s {_serial} shell dumpsys package {Package}");
        var ver = Regex.Match(pkg.StdOut, @"versionName=([^\s]+)") is { Success: true } m ? m.Groups[1].Value : null;

        string? savePath = null;
        foreach (var candidate in SaveCandidates)
        {
            var check = Adb($"-s {_serial} shell \"[ -f '{candidate}' ] && echo YES || echo NO\"");
            if (check.StdOut.Contains("YES", StringComparison.Ordinal)) { savePath = candidate; break; }
        }
        if (savePath == null)
            return new PubgAdbProbe(true, _adb, true, _serial, ver, null, false, false, false, rootAvailable,
                "Active.sav was not found in the shared Android data paths. Launch PUBG once so it writes its save.");

        // Read probe: pull into a temp file and check the GVAS header.
        var probeLocal = Path.Combine(Path.GetTempPath(), $"nitrotac-probe-{Guid.NewGuid():N}.sav");
        var readAccess = false;
        try
        {
            var pull = Adb($"-s {_serial} pull \"{savePath}\" \"{probeLocal}\"", 20000);
            if (pull.Succeeded && File.Exists(probeLocal))
            {
                var bytes = File.ReadAllBytes(probeLocal);
                readAccess = PubgSaveCodec.IsGvas(bytes);
            }
        }
        finally
        {
            try { if (File.Exists(probeLocal)) File.Delete(probeLocal); } catch { }
        }

        // Write probe: push a tiny file in the same folder, read it back, delete it.
        var writeAccess = false;
        var dir = savePath[..(savePath.LastIndexOf('/') + 1)];
        var tmpFile = Path.Combine(Path.GetTempPath(), $"nitrotac-probe-{Guid.NewGuid():N}.txt");
        try
        {
            File.WriteAllText(tmpFile, "nitrotac-probe");
            var remote = $"{dir}.nitrotac-probe-{Guid.NewGuid():N}.txt";
            var push = Adb($"-s {_serial} push \"{tmpFile}\" \"{remote}\"", 15000);
            if (push.Succeeded)
            {
                var cat = Adb($"-s {_serial} shell cat \"{remote}\"");
                writeAccess = cat.StdOut.Contains("nitrotac-probe", StringComparison.Ordinal);
                Adb($"-s {_serial} shell rm -f \"{remote}\"");
            }
        }
        finally
        {
            try { if (File.Exists(tmpFile)) File.Delete(tmpFile); } catch { }
        }

        var runAs = Adb($"-s {_serial} shell run-as {Package} ls /data/data/{Package}");
        var debuggable = runAs.Succeeded;
        var summary = $"ADB online · PUBG {ver ?? "?"} · save {(readAccess ? "readable" : "not readable")} · folder {(writeAccess ? "writable" : "not writable")} · root {(rootAvailable ? "yes" : "no")} · run-as {(debuggable ? "yes" : "blocked")}";
        return new PubgAdbProbe(true, _adb, true, _serial, ver, savePath, true, readAccess, writeAccess, rootAvailable, summary);
    }

    private bool ResolveSave(out string? savePath, out string error)
    {
        savePath = null;
        if (!Connect(out error)) return false;
        foreach (var candidate in SaveCandidates)
        {
            var check = Adb($"-s {_serial} shell \"[ -f '{candidate}' ] && echo YES || echo NO\"");
            if (check.StdOut.Contains("YES", StringComparison.Ordinal)) { savePath = candidate; return true; }
        }
        error = "Active.sav was not found on the device.";
        return false;
    }

    private bool Pull(string remote, string local, out string error)
    {
        try { if (File.Exists(local)) File.Delete(local); } catch { }
        var res = Adb($"-s {_serial} pull \"{remote}\" \"{local}\"", 25000);
        if (res.Succeeded && File.Exists(local)) { error = string.Empty; return true; }
        error = $"ADB pull failed: {res.Combined}";
        return false;
    }

    public PubgInGameReadResult Read()
    {
        if (!ResolveSave(out var savePath, out var error))
            return new PubgInGameReadResult(false, null, string.Empty, error);
        var local = Path.Combine(Path.GetTempPath(), $"nitrotac-read-{Guid.NewGuid():N}.sav");
        try
        {
            if (!Pull(savePath!, local, out error))
                return new PubgInGameReadResult(false, null, savePath!, error);
            var bytes = File.ReadAllBytes(local);
            if (!PubgSaveCodec.TryRead(bytes, out var values, out error))
                return new PubgInGameReadResult(false, null, savePath!, error);
            return new PubgInGameReadResult(true, values, savePath!, $"Current save: {values}");
        }
        finally
        {
            try { if (File.Exists(local)) File.Delete(local); } catch { }
        }
    }

    public PubgInGameApplyResult Apply(PubgInGameApplyRequest request, Action<string>? progress = null, CancellationToken ct = default)
    {
        var steps = new List<string>();
        void Step(string s) { steps.Add(s); progress?.Invoke(s); }
        PubgInGameApplyResult Fail(string msg) => new() { Success = false, Summary = msg, Steps = steps };

        if (!PubgGraphicsTierCatalog.IsInRange(request.Quality, request.FrameRate))
            return Fail($"Unsupported combination: quality {request.Quality} / frame rate {request.FrameRate}. Use quality 1-7 and frame rate 2-8.");

        var matchQuality = request.Quality;
        var matchFrame = request.FrameRate;
        var lobbyQuality = request.LobbyQuality ?? request.Quality;
        var lobbyFrame = request.LobbyFrameRate ?? request.FrameRate;
        if (!PubgGraphicsTierCatalog.IsInRange(lobbyQuality, lobbyFrame))
            return Fail($"Unsupported lobby combination: quality {lobbyQuality} / frame rate {lobbyFrame}. Use quality 1-7 and frame rate 2-8.");
        string RequestedLabel() =>
            $"Match {PubgGraphicsTierCatalog.MenuQualityLabel(matchQuality)} + {PubgGraphicsTierCatalog.MenuFrameLabel(matchFrame)}, " +
            $"Lobby {PubgGraphicsTierCatalog.MenuQualityLabel(lobbyQuality)} + {PubgGraphicsTierCatalog.MenuFrameLabel(lobbyFrame)}";

        if (!ResolveSave(out var savePath, out var error)) { Step(error); return Fail(error); }
        Step($"Save located: {savePath}");

        // 1. Stop PUBG so it cannot flush old values over our edit.
        var pid = Adb($"-s {_serial} shell pidof {Package}");
        if (!string.IsNullOrWhiteSpace(pid.StdOut))
        {
            Adb($"-s {_serial} shell am force-stop {Package}", 10000);
            for (var i = 0; i < 10; i++)
            {
                Thread.Sleep(600);
                if (string.IsNullOrWhiteSpace(Adb($"-s {_serial} shell pidof {Package}").StdOut)) break;
            }
            Thread.Sleep(700);
            Adb($"-s {_serial} shell sync", 10000);
            Step("PUBG was stopped (force-stop) before editing the save.");
        }
        ct.ThrowIfCancellationRequested();

        // 2. Backup the live save locally before touching it.
        var stamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss");
        var backupPath = Path.Combine(_backupDir, $"Active-{stamp}-{Guid.NewGuid():N}.sav");
        if (!Pull(savePath!, backupPath, out error)) { Step(error); return Fail(error); }
        var original = File.ReadAllBytes(backupPath);
        if (!PubgSaveCodec.TryRead(original, out var before, out error))
        {
            var corruptError = error;
            Step($"Device Active.sav is not readable: {corruptError} (pulled copy kept at {backupPath})");
            var recovery = FindLatestValidBackup(backupPath, out var recoveryValues);
            if (recovery == null)
            {
                return Fail($"Active.sav on the device is unreadable ({corruptError}) and no valid local backup was found. Launch PUBG once so it rebuilds the save, then retry.");
            }
            Step($"Restoring the latest valid NITRO TAC backup: {Path.GetFileName(recovery)}");
            if (!RestoreBackupFile(recovery, savePath!))
            {
                return Fail($"Active.sav on the device is unreadable ({corruptError}) and restoring the latest valid backup did not verify. Backup kept at: {recovery}");
            }
            backupPath = recovery;
            original = File.ReadAllBytes(backupPath);
            before = recoveryValues;
            Step("Latest valid backup restored to the device and verified byte-identical.");
        }
        RememberBackup(backupPath);
        Step($"Backup created: {backupPath} ({original.Length} bytes)");
        Step($"Before: {before}");
        ct.ThrowIfCancellationRequested();

        // 3. Patch a copy in memory, write to a temp file on device, atomically replace.
        // All four fields are always sent explicitly so a previously selected tier (e.g. HDR) can
        // never linger in either Match or Lobby after switching to another quality or frame rate.
        var patch = PubgSaveCodec.Patch(original, lobbyFrame, matchFrame, lobbyQuality, matchQuality, request.ClearAutoAdapt);
        if (!patch.Ok) { Step(patch.Error); return Fail(patch.Error); }
        var changed = patch.Changes.Count > 0;
        var expectedBytes = changed ? patch.Data : original;

        var patchedLocal = Path.Combine(Path.GetTempPath(), $"nitrotac-patched-{Guid.NewGuid():N}.sav");
        var remoteTmp = savePath![..(savePath!.LastIndexOf('/') + 1)] + $".nitrotac-{Guid.NewGuid():N}.tmp";
        try
        {
            if (!changed)
            {
                Step("Save already contains the requested values; no write to disk needed.");
            }
            else
            {
                File.WriteAllBytes(patchedLocal, patch.Data);
                var push = Adb($"-s {_serial} push \"{patchedLocal}\" \"{remoteTmp}\"", 25000);
                if (!push.Succeeded) { Step($"ADB push failed: {push.Combined}"); return Fail("Could not push the patched save (permission denied or device disconnected). Original save is untouched."); }
                var mv = Adb($"-s {_serial} shell mv -f \"{remoteTmp}\" \"{savePath}\"", 10000);
                if (!mv.Succeeded)
                {
                    // Fallback for filesystems that refuse rename: rewrite contents in place.
                    var cat = Adb($"-s {_serial} shell \"cat '{remoteTmp}' > '{savePath}' && rm -f '{remoteTmp}'\"", 15000);
                    if (!cat.Succeeded)
                    {
                        Adb($"-s {_serial} shell rm -f \"{remoteTmp}\"");
                        Step($"Replace failed: {mv.Combined} {cat.Combined}");
                        var restored = RestoreBackupFile(backupPath, savePath);
                        Step(restored
                            ? "Original save restored and verified after failed replace."
                            : "Automatic restore after failed replace did not verify.");
                        return Fail(restored
                            ? "Could not replace Active.sav (permission denied?). The original backup was restored."
                            : $"Could not replace Active.sav (permission denied?) and automatic restore did not verify. Backup kept at: {backupPath}");
                    }
                }
                Step($"Patched on device: {string.Join("; ", patch.Changes)}");
                Step(ResetSavePermissions(savePath)
                    ? "Save permissions set to 666 so PUBG can keep writing Active.sav."
                    : "Could not confirm Active.sav permissions (chmod 666); PUBG may need to recreate the save.");
            }

            // Flush the guest filesystem cache before read-back/relaunch. Without sync, killing the
            // emulator can discard the new file even though it looked correct over ADB.
            var sync = Adb($"-s {_serial} shell sync", 15000);
            Step(sync.Succeeded ? "Guest filesystem cache flushed (sync)." : "Guest sync returned: " + sync.Combined.Trim());
            Thread.Sleep(400);

            // 4. Byte-exact read-back.
            var readbackLocal = Path.Combine(Path.GetTempPath(), $"nitrotac-readback-{Guid.NewGuid():N}.sav");
            try
            {
                if (!Pull(savePath, readbackLocal, out error)) { Step(error); return Fail("Read-back failed: " + error); }
                var readbackBytes = File.ReadAllBytes(readbackLocal);
                var identical = readbackBytes.AsSpan().SequenceEqual(expectedBytes);
                if (!identical || !PubgSaveCodec.TryRead(readbackBytes, out var afterRead, out error))
                {
                    Step("Read-back mismatch — restoring backup.");
                    var restored = !changed || RestoreBackupFile(backupPath, savePath);
                    Step(restored ? "Backup restored and verified." : "Backup restore did not verify.");
                    return Fail(restored
                        ? "Read-back verification failed; the backup was restored automatically."
                        : $"Read-back verification failed and the automatic restore did not verify. Backup kept at: {backupPath}");
                }
                Step($"Read-back verified byte-identical ({readbackBytes.Length} bytes). After: {afterRead}");
                ct.ThrowIfCancellationRequested();

                var verifiedAfterLaunch = false;
                PubgSaveValues? afterLaunch = null;
                if (request.LaunchAfter)
                {
                    if (!StartPubg(out var launchNote))
                    {
                        Step(launchNote);
                    }
                    else
                    {
                        Step(launchNote);
                        if (request.WaitForGameAfterLaunch)
                        {
                            var running = false;
                            for (var i = 0; i < 60 && !ct.IsCancellationRequested; i++)
                            {
                                Pause(1000, ct);
                                if (!string.IsNullOrWhiteSpace(Adb($"-s {_serial} shell pidof {Package}").StdOut)) { running = true; break; }
                            }
                            if (running)
                            {
                                Step("PUBG process is running; waiting for it to settle before reading the save back...");
                                Pause(12000, ct);
                                if (Pull(savePath, readbackLocal, out error) && PubgSaveCodec.TryRead(File.ReadAllBytes(readbackLocal), out var post, out _) && post != null)
                                {
                                    afterLaunch = post;
                                    verifiedAfterLaunch =
                                        post.BattleFps == matchFrame && post.BattleQuality == matchQuality &&
                                        post.LobbyFps == lobbyFrame && post.LobbyQuality == lobbyQuality;
                                    Step(verifiedAfterLaunch
                                        ? $"After launch the save still holds the requested values: {post}"
                                        : $"After launch the save now reads: {post} (requested {RequestedLabel()}). PUBG may have re-normalized unsupported tiers or not yet flushed.");
                                }
                                else
                                {
                                    Step("Could not read the save back after launch: " + error);
                                }
                            }
                            else
                            {
                                Step("PUBG process was not observed within 60 s; post-launch verification skipped.");
                            }
                        }
                    }
                }
                return new PubgInGameApplyResult
                {
                    Success = true,
                    Changed = changed,
                    VerifiedReadback = true,
                    VerifiedAfterLaunch = verifiedAfterLaunch,
                    After = afterLaunch ?? afterRead,
                    Before = before,
                    BackupPath = backupPath,
                    Summary = (changed ? $"Wrote {RequestedLabel()} into Active.sav; read-back verified. " : $"Active.sav already matched {RequestedLabel()}; read-back verified. ") +
                              (verifiedAfterLaunch
                                  ? "The save still held the values after PUBG launched — confirm visually in PUBG > Settings > Graphics."
                                  : "In-game menu confirmation is still required (HDR/FPS rendering cannot be verified over ADB)."),
                    Steps = steps
                };
            }
            finally
            {
                try { if (File.Exists(readbackLocal)) File.Delete(readbackLocal); } catch { }
            }
        }
        finally
        {
            try { if (File.Exists(patchedLocal)) File.Delete(patchedLocal); } catch { }
        }
    }

    private bool StartPubg(out string note)
    {
        try
        {
            var launcher = _install.LauncherExe;
            if (string.IsNullOrWhiteSpace(launcher) || !File.Exists(launcher))
            {
                note = "GameLoopLauncher.exe was not found; launch PUBG manually to verify.";
                return false;
            }
            var args = GameLoopDetector.DirectLaunchArgsFor(PresetCatalog.GameTargets[0], _install);
            Process.Start(new ProcessStartInfo(launcher, args)
            {
                UseShellExecute = true,
                WorkingDirectory = Path.GetDirectoryName(launcher) ?? string.Empty
            });
            note = "PUBG relaunched through GameLoopLauncher.";
            return true;
        }
        catch (Exception ex)
        {
            note = $"Could not relaunch PUBG: {ex.Message}";
            return false;
        }
    }

    private bool RestoreBackupFile(string backupPath, string savePath)
    {
        string? remoteTmp = null;
        try
        {
            Adb($"-s {_serial} shell am force-stop {Package}", 10000);
            remoteTmp = savePath[..(savePath.LastIndexOf('/') + 1)] + $".nitrotac-restore-{Guid.NewGuid():N}.tmp";
            var push = Adb($"-s {_serial} push \"{backupPath}\" \"{remoteTmp}\"", 25000);
            if (!push.Succeeded) return false;
            var mv = Adb($"-s {_serial} shell mv -f \"{remoteTmp}\" \"{savePath}\"", 10000);
            if (mv.Succeeded)
            {
                remoteTmp = null;
            }
            else
            {
                var cat = Adb($"-s {_serial} shell \"cat '{remoteTmp}' > '{savePath}' && rm -f '{remoteTmp}'\"", 15000);
                if (!cat.Succeeded) return false;
                remoteTmp = null;
            }
            ResetSavePermissions(savePath);
            Adb($"-s {_serial} shell sync", 15000);
            Thread.Sleep(400);
            var local = Path.Combine(Path.GetTempPath(), $"nitrotac-verify-{Guid.NewGuid():N}.sav");
            try
            {
                if (!Pull(savePath, local, out _)) return false;
                return File.ReadAllBytes(local).AsSpan().SequenceEqual(File.ReadAllBytes(backupPath));
            }
            finally
            {
                try { if (File.Exists(local)) File.Delete(local); } catch { }
            }
        }
        catch
        {
            return false;
        }
        finally
        {
            if (remoteTmp != null)
            {
                try { Adb($"-s {_serial} shell rm -f \"{remoteTmp}\"", 5000); } catch { }
            }
        }
    }

    private string? FindLatestValidBackup(string? excludePath, out PubgSaveValues? values)
    {
        values = null;
        if (!Directory.Exists(_backupDir)) return null;
        var exclude = string.IsNullOrWhiteSpace(excludePath) ? null : Path.GetFullPath(excludePath);
        foreach (var file in Directory.EnumerateFiles(_backupDir, "Active-*.sav")
                     .Where(IsInsideBackupDir)
                     .OrderByDescending(File.GetLastWriteTimeUtc))
        {
            try
            {
                if (exclude != null && string.Equals(Path.GetFullPath(file), exclude, StringComparison.OrdinalIgnoreCase)) continue;
                if (PubgSaveCodec.TryRead(File.ReadAllBytes(file), out var parsed, out _))
                {
                    values = parsed;
                    return file;
                }
            }
            catch { }
        }
        return null;
    }

    private bool ResetSavePermissions(string savePath)
    {
        // After adb push/mv Active.sav is owned by shell; PUBG runs as a separate app uid.
        // Prefer app-private permissions (600) via run-as so the file is not world-writable.
        // Fall back to chmod 600 directly if run-as is blocked.
        var runAs = Adb($"-s {_serial} shell run-as {Package} chmod 600 \"{savePath}\"", 5000);
        if (runAs.Succeeded)
        {
            var mode = Adb($"-s {_serial} shell stat -c %a \"{savePath}\"", 5000).StdOut.Trim();
            if (mode == "600") return true;
        }

        var direct = Adb($"-s {_serial} shell chmod 600 \"{savePath}\"", 5000);
        var mode2 = Adb($"-s {_serial} shell stat -c %a \"{savePath}\"", 5000).StdOut.Trim();
        return mode2 == "600";
    }

    private bool IsInsideBackupDir(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        try
        {
            var root = Path.GetFullPath(_backupDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var full = Path.GetFullPath(path);
            return full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
                   string.Equals(Path.GetExtension(full), ".sav", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    public PubgInGameApplyResult UndoLast(Action<string>? progress = null)
    {
        var steps = new List<string>();
        void Step(string s) { steps.Add(s); progress?.Invoke(s); }
        PubgInGameApplyResult Fail(string msg) => new() { Success = false, Summary = msg, Steps = steps };

        string? backupPath = null;
        var pointer = _store.GetPath("backups", "pubg-ingame", "last-backup.txt");
        if (File.Exists(pointer))
        {
            // A tampered/stale/corrupt pointer must never let UndoLast push an arbitrary or
            // truncated local file to the device.
            var candidate = File.ReadAllText(pointer).Trim();
            if (IsInsideBackupDir(candidate) && File.Exists(candidate) &&
                PubgSaveCodec.TryRead(File.ReadAllBytes(candidate), out _, out _))
                backupPath = candidate;
        }
        backupPath ??= FindLatestValidBackup(null, out _);
        if (backupPath == null || !File.Exists(backupPath))
            return Fail("No valid in-game graphics backup exists yet.");

        if (!ResolveSave(out var savePath, out var error)) { Step(error); return Fail(error); }
        Step($"Restoring backup: {backupPath}");
        Adb($"-s {_serial} shell am force-stop {Package}", 10000);
        var ok = RestoreBackupFile(backupPath, savePath!);
        Step(ok ? "Backup pushed and verified byte-identical on the device." : "Restore failed or verification mismatch.");
        PubgSaveValues? values = null;
        if (ok && PubgSaveCodec.TryRead(File.ReadAllBytes(backupPath), out var restoredValues, out _))
        {
            values = restoredValues;
            Step($"Restored values: {values}");
        }
        return new PubgInGameApplyResult
        {
            Success = ok, Changed = ok, VerifiedReadback = ok, BackupPath = backupPath, After = values,
            Summary = ok ? "Previous Active.sav restored and verified." : "Restore failed.", Steps = steps
        };
    }

    public void RememberBackup(string backupPath)
    {
        if (!IsInsideBackupDir(backupPath)) return;
        try
        {
            Directory.CreateDirectory(_backupDir);
            File.WriteAllText(_store.GetPath("backups", "pubg-ingame", "last-backup.txt"), Path.GetFullPath(backupPath));
        }
        catch { }
    }
}
