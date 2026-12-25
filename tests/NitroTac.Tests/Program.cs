using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using NitroTac.Core.Models;
using NitroTac.Core.Services;
using NitroTac.Core.Util;

int passed = 0;
int failed = 0;

void Check(string name, Action test)
{
    try
    {
        test();
        passed++;
        Console.WriteLine($"[PASS] {name}");
    }
    catch (Exception ex)
    {
        failed++;
        Console.WriteLine($"[FAIL] {name}: {ex.Message}");
    }
}

void Assert(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
}

static byte[] BuildProp(string name, string typeName, byte[] value)
{
    using var ms = new MemoryStream();
    using var w = new BinaryWriter(ms);
    var nb = System.Text.Encoding.ASCII.GetBytes(name + "\0");
    var tn = System.Text.Encoding.ASCII.GetBytes(typeName + "\0");
    w.Write(nb.Length); w.Write(nb);
    w.Write(tn.Length); w.Write(tn);
    if (typeName == "IntProperty") { w.Write(4); w.Write(new byte[5]); }
    else { w.Write(new byte[8]); }
    w.Write(value);
    return ms.ToArray();
}

static byte[] BuildSave(int lobbyFps, int battleFps, int lobbyQ, int battleQ, int autoAdapt)
{
    using var ms = new MemoryStream();
    ms.Write("GVAS"u8);
    ms.Write(new byte[8]);
    ms.Write(BuildProp("LobbyFPS", "IntProperty", BitConverter.GetBytes(lobbyFps)));
    ms.Write(BuildProp("BattleFPS", "IntProperty", BitConverter.GetBytes(battleFps)));
    ms.Write(BuildProp("LobbyRenderQuality", "IntProperty", BitConverter.GetBytes(lobbyQ)));
    ms.Write(BuildProp("BattleRenderQuality", "IntProperty", BitConverter.GetBytes(battleQ)));
    ms.Write(BuildProp("DeviceAutoAdaptEX", "BoolProperty", new[] { (byte)autoAdapt }));
    ms.Write(BuildProp("HasGraphicsSeparateConfig", "BoolProperty", new byte[] { 1 }));
    return ms.ToArray();
}

static string FindBundledBaseKeymap()
{
    var dir = new DirectoryInfo(AppContext.BaseDirectory);
    for (var i = 0; i < 10 && dir != null; i++, dir = dir.Parent)
    {
        var candidate = Path.Combine(dir.FullName, "src", "NitroTac.App", "Assets", "Keymaps", "com.tencent.ig.keymap.xml");
        if (File.Exists(candidate)) return candidate;
    }
    throw new FileNotFoundException("Bundled base keymap not found from test output folder.");
}

static string CreateKeymapTestDb(string path)
{
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    using var conn = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={path}");
    conn.Open();
    using (var cmd = conn.CreateCommand())
    {
        cmd.CommandText = @"
CREATE TABLE configs (id INTEGER PRIMARY KEY, key TEXT, value TEXT, encrypt INTEGER, json_data TEXT);
CREATE TABLE key_map_configs_cache_official (key TEXT PRIMARY KEY, value0 TEXT, value1 TEXT);
CREATE TABLE key_map_screenshot (pkg_name TEXT, mode_id TEXT, solution_id TEXT, pic BLOB);
CREATE TABLE key_map_aux_setting (pkg_name TEXT PRIMARY KEY, tips INTEGER, remark INTEGER);";
        cmd.ExecuteNonQuery();
    }
    using (var cmd = conn.CreateCommand())
    {
        cmd.CommandText = @"INSERT INTO configs (key, value, encrypt, json_data)
VALUES ('androws.com.tencent.ig.local_user_config', $local, 0, ''),
       ('androws.com.tencent.ig.smk', '<root>ORIGINAL_KEYS</root>', 0, '');";
        cmd.Parameters.AddWithValue("$local",
            "{\"landscape_render_wnd_size\":[2560,1440],\"frame_rate\":120,\"clarity\":2,\"aspect_ratio\":5,\"user_select_aspect_ratio\":false,\"resolution\":[0,0]}");
        cmd.ExecuteNonQuery();
    }
    using (var cmd = conn.CreateCommand())
    {
        cmd.CommandText = @"INSERT INTO key_map_configs_cache_official (key, value0, value1)
VALUES ('keymap_mode.unlogin.com.tencent.ig.5', $mode, '0'),
       ('lastmodeid.unlogin.com.tencent.ig', '5', ''),
       ('keymap_data.unlogin.com.tencent.ig.5.1797819363767', 'ORIGINAL_XML', '0');";
        cmd.Parameters.AddWithValue("$mode",
            "{\"modeId\":5,\"solutions\":{\"1797819363767\":{\"inputType\":1,\"level\":0,\"solutionId\":\"1797819363767\",\"solutionName\":\"GL FINAL 29 2K\",\"sourceDesc\":{\"solutionId\":\"1797819363767\",\"sourceType\":0}}},\"lastSolutionId\":\"1797819363767\",\"lastSolutionIdType\":{\"id\":\"1797819363767\",\"type\":0}}");
        cmd.ExecuteNonQuery();
    }
    return path;
}

static string ReadDbScalar(string path, string sql, params (string Name, object Value)[] args)
{
    using var conn = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={path}");
    conn.Open();
    using var cmd = conn.CreateCommand();
    cmd.CommandText = sql;
    foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value);
    return cmd.ExecuteScalar()?.ToString() ?? "";
}

static string FindRepoRoot()
{
    var dir = new DirectoryInfo(AppContext.BaseDirectory);
    for (var i = 0; i < 12 && dir != null; i++, dir = dir.Parent)
    {
        if (File.Exists(Path.Combine(dir.FullName, "Directory.Build.props")) &&
            File.Exists(Path.Combine(dir.FullName, "NITRO_TAC.slnx")))
            return dir.FullName;
    }
    throw new DirectoryNotFoundException("Repository root not found from test output folder.");
}

static string PowerShellExe()
{
    var candidate = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe");
    return File.Exists(candidate) ? candidate : "powershell.exe";
}

static (int Code, string Output) RunProcess(string fileName, string arguments, int timeoutMs = 30000)
{
    var psi = new ProcessStartInfo(fileName, arguments)
    {
        UseShellExecute = false,
        CreateNoWindow = true,
        RedirectStandardOutput = true,
        RedirectStandardError = true
    };
    using var process = Process.Start(psi) ?? throw new InvalidOperationException("Could not start " + fileName);
    var stdout = process.StandardOutput.ReadToEndAsync();
    var stderr = process.StandardError.ReadToEndAsync();
    if (!process.WaitForExit(timeoutMs))
    {
        try { process.Kill(entireProcessTree: true); } catch { }
        throw new TimeoutException($"{fileName} timed out after {timeoutMs} ms");
    }
    process.WaitForExit();
    return (process.ExitCode, stdout.GetAwaiter().GetResult() + stderr.GetAwaiter().GetResult());
}

static string BuildPatchZipForTest(
    string workDir,
    string zipName,
    string baseVersion,
    string targetVersion,
    (string Path, string Content)[] files,
    string[]? removed = null)
{
    var src = Path.Combine(workDir, "patchsrc_" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(src);
    var entries = new List<string>();
    foreach (var (rel, content) in files)
    {
        var bytes = Encoding.UTF8.GetBytes(content);
        var dest = Path.Combine(src, rel.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        File.WriteAllBytes(dest, bytes);
        var hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        entries.Add($"{{\"path\":{JsonSerializer.Serialize(rel)},\"sha256\":\"{hash}\",\"size\":{bytes.Length}}}");
    }
    var removedJson = string.Join(",", (removed ?? []).Select(r => JsonSerializer.Serialize(r)));
    var manifest = $"{{\"format\":1,\"version\":\"{targetVersion}\",\"baseVersion\":\"{baseVersion}\",\"files\":[{string.Join(",", entries)}],\"removed\":[{removedJson}]}}";
    File.WriteAllText(Path.Combine(src, DeltaUpdateService.ManifestFileName), manifest, new UTF8Encoding(false));
    var zip = Path.Combine(workDir, zipName);
    if (File.Exists(zip)) File.Delete(zip);
    ZipFile.CreateFromDirectory(src, zip);
    return zip;
}

static (int Code, string Log) RunApplyForTest(
    string workDir,
    PreparedPatch patch,
    string installDir,
    int retryCount = 2,
    int retryDelayMs = 10)
{
    var scriptPath = Path.Combine(workDir, "apply_" + Guid.NewGuid().ToString("N") + ".ps1");
    var logPath = Path.Combine(workDir, "apply_" + Guid.NewGuid().ToString("N") + ".log");
    var script = DeltaUpdateService.BuildApplyScript(
        patch, installDir, 0, logPath,
        waitForProcess: false, relaunch: false,
        retryCount: retryCount, retryDelayMs: retryDelayMs);
    File.WriteAllText(scriptPath, script, new UTF8Encoding(false));
    var run = RunProcess(PowerShellExe(), $"-NoProfile -ExecutionPolicy Bypass -File \"{scriptPath}\"", 40000);
    var log = File.Exists(logPath) ? File.ReadAllText(logPath) : string.Empty;
    return (run.Code, log + "\n" + run.Output);
}

var tempRoot = Path.Combine(Path.GetTempPath(), $"nitro_tac_test_{Guid.NewGuid():N}");
Directory.CreateDirectory(tempRoot);

try
{
    Check("DisplayProfile.Normalize clamps invalid values", () =>
    {
        var p = new DisplayProfile
        {
            Width = 99999,
            Height = 100,
            LobbyFps = 77,
            MatchFps = 500,
            SceneScalePercent = 300,
            Dpi = 10,
            AntiAliasing = 8,
            FsrSharpnessPercent = -50
        };
        p.Normalize();
        Assert(p.Width == 3840, "Width clamp failed");
        Assert(p.Height == 576, "Height clamp failed");
        Assert(p.LobbyFps == 60, "LobbyFps fallback failed");
        Assert(p.MatchFps == 90, "MatchFps fallback failed");
        Assert(p.SceneScalePercent == 150, "SceneScale clamp failed");
        Assert(p.Dpi == 120, "DPI clamp failed");
        Assert(p.AntiAliasing == 2, "AA fallback failed");
        Assert(p.FsrSharpnessPercent == 0, "FSR sharpness clamp failed");
    });

    Check("JsonStore saves atomically and loads back accurately", () =>
    {
        var store = new JsonStore(Path.Combine(tempRoot, "store1"));
        var settings = new AppSettings { Language = "ar", AutoBackupBeforeApply = false, LastProfileName = "Test", QuickStartGuideCompleted = true };
        store.Save("settings.json", settings);
        Assert(!File.Exists(store.GetPath("settings.json.tmp")), "Temp file should be removed");
        var loaded = store.Load("settings.json", () => new AppSettings());
        Assert(loaded.Language == "ar" && !loaded.AutoBackupBeforeApply && loaded.QuickStartGuideCompleted, "Settings round-trip failed");
    });

    Check("DisplayConfigService preview diff & backup/restore (safe mode)", () =>
    {
        var store = new JsonStore(Path.Combine(tempRoot, "display"));
        // Keep this safe-mode test away from the machine's real Configs.db.
        var svc = new DisplayConfigService(store, new GameLoopConfigsDbService(Path.Combine(tempRoot, "display-no-configs.db")));
        var noInstall = new GameLoopInstallInfo { Detected = false };

        var initial = svc.LoadProfile();
        var updated = PresetCatalog.DisplayPresets.First(p => p.Id == "ultra-hd-4k-120").Clone();
        var diffs = svc.PreviewDiff(initial, updated);
        Assert(diffs.Count >= 4, "Expected multiple diff entries");

        var applyRes = svc.Apply(updated, noInstall, createBackup: true);
        Assert(applyRes.Success && svc.HasBackup(), "Backup was not created");

        var afterApply = svc.LoadProfile();
        Assert(afterApply.Width == 3840 && afterApply.MatchFps == 120, "Updated profile not saved");

        var restoreRes = svc.RestoreBackup(noInstall);
        Assert(restoreRes.Success, "Restore failed");
        var afterRestore = svc.LoadProfile();
        Assert(afterRestore.Width == initial.Width, "Restored profile did not match initial");
    });

    Check("DeviceProfileService validates OS headroom warnings", () =>
    {
        var store = new JsonStore(Path.Combine(tempRoot, "device"));
        var svc = new DeviceProfileService(store);
        var greedy = new DeviceProfile { Manufacturer = "Test", Model = "X1", CpuCores = 16, RamMb = 15000 };
        var res = svc.ValidateAgainstHost(greedy, hostLogicalCores: 8, hostRamGb: 16);
        Assert(res.Warnings.Count == 2, $"Expected 2 warnings, got {res.Warnings.Count}");
    });

    Check("BoostLabService.BuildAffinityMask reserves OS cores", () =>
    {
        var mask8 = BoostLabService.BuildAffinityMask(8, 2);
        // Cores 2..7 => 0b11111100 = 252
        Assert(mask8 == 0b11111100, $"Unexpected 8-core mask: {mask8}");
        var mask2 = BoostLabService.BuildAffinityMask(2, 2);
        Assert(mask2 > 0, "Affinity mask must never be zero");
    });

    Check("StorageBackupService creates SHA-256 verified backup and fast-imports", () =>
    {
        var store = new JsonStore(Path.Combine(tempRoot, "storage"));
        var svc = new StorageBackupService(store);
        var src = Path.Combine(tempRoot, "game_src");
        var bkpRoot = Path.Combine(tempRoot, "bkp_root");
        var restoreDst = Path.Combine(tempRoot, "restore_dst");
        Directory.CreateDirectory(Path.Combine(src, "paks"));
        File.WriteAllText(Path.Combine(src, "config.ini"), "quality=hdr\nfps=120");
        File.WriteAllBytes(Path.Combine(src, "paks", "sample.pak"), new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });

        var rec = svc.CreateBackupAsync(src, bkpRoot, "SmokeBackup", "PUBG").GetAwaiter().GetResult();
        Assert(rec.FileCount == 2, "Backup file count mismatch");
        Assert(StorageBackupService.VerifyBackupIntegrity(rec), "Backup SHA-256 verification failed");

        var (ok, count, _) = svc.FastImportAsync(rec, restoreDst).GetAwaiter().GetResult();
        Assert(ok && count == 2, "Fast import failed");
        Assert(File.Exists(Path.Combine(restoreDst, "paks", "sample.pak")), "Imported file missing");

        // Tamper test: must detect modified manifest
        File.AppendAllText(Path.Combine(rec.BackupPath, "_nitro_manifest.sha256"), "TAMPERED");
        Assert(!StorageBackupService.VerifyBackupIntegrity(rec), "Tampered manifest must fail verification");
    });

    Check("PcCheckService runs full host scan and computes valid score", () =>
    {
        var svc = new PcCheckService();
        var report = svc.RunFullScan(new GameLoopInstallInfo { Detected = false });
        Assert(report.Checks.Count == 13, $"Expected 13 checks, got {report.Checks.Count}");
        Assert(report.ReadinessScore is >= 20 and <= 100, "Score out of bounds");
        var text = PcCheckService.FormatReportText(report);
        Assert(text.Contains("NITRO TAC Diagnostic Report"), "Report formatting missing header");
    });

    Check("SystemIntegrationService.ParseLogicalCpuSpec handles ranges", () =>
    {
        var mask = SystemIntegrationService.ParseLogicalCpuSpec("0-3, 6", 8);
        Assert(mask == 0b01001111, $"Unexpected mask: {mask}");
        var empty = SystemIntegrationService.ParseLogicalCpuSpec("", 8);
        Assert(empty == 0, "Empty spec should return 0");
    });

    Check("PresetCatalog includes REDMAGIC 9 Pro device preset", () =>
    {
        Assert(PresetCatalog.DevicePresets.Any(d => d.Name == "REDMAGIC 9 Pro" && d.Manufacturer == "nubia"),
            "Missing REDMAGIC 9 Pro preset");
    });

    Check("NetworkOptimizerService reads adapter summary safely", () =>
    {
        var summary = NetworkOptimizerService.GetActiveAdapterSummary();
        Assert(!string.IsNullOrWhiteSpace(summary), "Adapter summary should not be blank");
    });

    Check("BoostLabService.DiscoverCacheFolders & CleanCache handles GameLoop folders safely", () =>
    {
        var fakeRoot = Path.Combine(tempRoot, "FakeGameLoop", "Application", "7.0.192.0");
        var cacheDir = Path.Combine(fakeRoot, "ShaderCache");
        Directory.CreateDirectory(cacheDir);
        File.WriteAllText(Path.Combine(cacheDir, "shader_01.bin"), "cached_data");

        var install = new GameLoopInstallInfo { Detected = true, RootPath = fakeRoot };
        var folders = BoostLabService.DiscoverCacheFolders(install);
        Assert(folders.Any(f => f.Equals(cacheDir, StringComparison.OrdinalIgnoreCase)),
            "ShaderCache folder was not discovered");

        var scan = BoostLabService.ScanCache(install);
        Assert(scan.Exists && scan.FileCount >= 1, "ScanCache did not find dummy cache file");

        var (deleted, freed, _) = BoostLabService.CleanCache(cacheDir);
        Assert(deleted == 1 && freed > 0, "CleanCache did not remove dummy cache file");
    });

    Check("GameLoopDetector detects GameLoop 7.x LauncherExe & EmulatorExe", () =>
    {
        var glApp = Path.Combine(tempRoot, "FakeGL", "Application");
        var verDir = Path.Combine(glApp, "7.0.192.0");
        Directory.CreateDirectory(verDir);
        File.WriteAllText(Path.Combine(glApp, "GameLoopLauncher.exe"), "stub");
        File.WriteAllText(Path.Combine(verDir, "GameLoopEmulator.exe"), "stub");

        var info = new GameLoopDetector().Detect(glApp);
        Assert(info.Detected, "GameLoop 7.x should be detected");
        Assert(info.LauncherExe != null && info.LauncherExe.EndsWith("GameLoopLauncher.exe"), "LauncherExe missing");
        Assert(info.EmulatorExe != null && info.EmulatorExe.EndsWith("GameLoopEmulator.exe"), "EmulatorExe missing");
    });

    Check("GameLoopConfigsDbService updates resolution, aspect ratio, clarity, FPS, PUBG profile, and device", () =>
    {
        var dbPath = Path.Combine(tempRoot, "Configs.db");
        using (var conn = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={dbPath}"))
        {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "CREATE TABLE configs (id INTEGER PRIMARY KEY, key TEXT, value TEXT, encrypt INTEGER, json_data TEXT);";
            cmd.ExecuteNonQuery();
            cmd.CommandText = "INSERT INTO configs (key, value, encrypt, json_data) VALUES ('androws.com.tencent.ig.local_user_config', '{}', 0, '');";
            cmd.ExecuteNonQuery();
            cmd.CommandText = "INSERT INTO configs (key, value, encrypt, json_data) VALUES ('androws.com.tencent.ig.guest_config', '{}', 0, '');";
            cmd.ExecuteNonQuery();
            cmd.CommandText = "INSERT INTO configs (key, value, encrypt, json_data) VALUES ('androws.com.tencent.ig.smk', '<root>ORIGINAL_KEYS</root>', 0, '');";
            cmd.ExecuteNonQuery();
        }

        var dbSvc = new GameLoopConfigsDbService(dbPath);
        var disp = new DisplayProfile { Width = 2560, Height = 1440, MatchFps = 120, Quality = GraphicsQuality.HD, IpadViewMode = "ipad-4-3" };
        Assert(dbSvc.ApplyDisplaySettings(disp, out var note1), $"ApplyDisplaySettings failed: {note1}");
        Assert(note1.Contains("Verified"), $"Expected Verified note, got: {note1}");

        // Selective apply check: second apply with identical values must skip rewrite
        Assert(dbSvc.ApplyDisplaySettings(disp, out var note2), $"Second ApplyDisplaySettings failed: {note2}");
        Assert(note2.Contains("already up-to-date"), $"Expected selective skip, got: {note2}");

        var dev = new DeviceProfile { Manufacturer = "nubia", Model = "NX769J" };
        Assert(dbSvc.ApplyDeviceProfile(dev, out _), "ApplyDeviceProfile failed");

        using (var conn = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={dbPath}"))
        {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT value FROM configs WHERE key = 'androws.com.tencent.ig.local_user_config'";
            var json = System.Text.Json.Nodes.JsonNode.Parse(cmd.ExecuteScalar()?.ToString() ?? "{}")!.AsObject();
            Assert(json["landscape_render_wnd_size"]![0]!.GetValue<int>() == 2560 && json["landscape_render_wnd_size"]![1]!.GetValue<int>() == 1920,
                $"2K on 4:3 canvas must write 2560x1920 render size: {json.ToJsonString()}");
            Assert(json["resolution"]![0]!.GetValue<int>() == 2560 && json["resolution"]![1]!.GetValue<int>() == 1920,
                $"Explicit resolution must be 2560x1920 (enlarges virtual display): {json.ToJsonString()}");
            Assert(json["landscape_size"]![0]!.GetValue<int>() == 2560 && json["landscape_size"]![1]!.GetValue<int>() == 1920,
                $"landscape_size must be 2560x1920: {json.ToJsonString()}");
            Assert(json["frame_rate"]!.GetValue<int>() == 120, "frame_rate not written");
            Assert(json["clarity"]!.GetValue<int>() == 2, $"2K must map to clarity=2, got {json["clarity"]}");
            Assert(json["aspect_ratio"]!.GetValue<int>() == 4, $"4:3 must map to aspect_ratio=4, got {json["aspect_ratio"]}");
            Assert(json["user_select_aspect_ratio"]!.GetValue<bool>(), "user_select_aspect_ratio must be true for iPad aspect");

            cmd.CommandText = "SELECT value FROM configs WHERE key = 'gameloop.game_display.profile.pubgm_global'";
            var pubgRaw = cmd.ExecuteScalar()?.ToString() ?? "";
            Assert(pubgRaw.Length > 0, "PUBG per-game profile row was not written");
            var pubg = System.Text.Json.Nodes.JsonNode.Parse(pubgRaw)!.AsObject();
            Assert(pubg["version"]!.GetValue<int>() == 1, "PUBG profile version must be 1");
            Assert(pubg["resolution"]!.GetValue<int>() == 2, $"2K must map to PUBG resolution=2, got {pubg["resolution"]}");
            Assert(pubg["render_quality"]!.GetValue<int>() == 2, $"HD must map to render_quality=2, got {pubg["render_quality"]}");

            cmd.CommandText = "SELECT value FROM configs WHERE key = 'androws.com.tencent.ig.smk'";
            var smk = cmd.ExecuteScalar()?.ToString() ?? "";
            Assert(smk == "<root>ORIGINAL_KEYS</root>", "Original keymap must never be modified or deleted");
        }

        // Auto quality omits render_quality; custom/900p resolution + old iPad label normalization
        var disp2 = new DisplayProfile { Width = 1600, Height = 900, MatchFps = 90, Quality = GraphicsQuality.Auto, IpadViewMode = "iPad Pro 11\"" };
        Assert(dbSvc.ApplyDisplaySettings(disp2, out var note3), $"Auto quality apply failed: {note3}");
        using (var conn = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={dbPath}"))
        {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT value FROM configs WHERE key = 'androws.com.tencent.ig.local_user_config'";
            var json = System.Text.Json.Nodes.JsonNode.Parse(cmd.ExecuteScalar()?.ToString() ?? "{}")!.AsObject();
            Assert(json["clarity"]!.GetValue<int>() == 4, $"900p must map to clarity=4, got {json["clarity"]}");
            Assert(json["aspect_ratio"]!.GetValue<int>() == 3, $"3:2 must map to aspect_ratio=3, got {json["aspect_ratio"]}");
            Assert(json["frame_rate"]!.GetValue<int>() == 90, "frame_rate not updated to 90");
            Assert(json["landscape_render_wnd_size"]![0]!.GetValue<int>() == 1600 && json["landscape_render_wnd_size"]![1]!.GetValue<int>() == 1066,
                $"900p must adapt to 3:2 canvas (1600x1066): {json.ToJsonString()}");
            Assert(json["resolution"]![0]!.GetValue<int>() == 1600 && json["resolution"]![1]!.GetValue<int>() == 1066,
                "Explicit resolution must follow the 3:2 canvas");

            cmd.CommandText = "SELECT value FROM configs WHERE key = 'gameloop.game_display.profile.pubgm_global'";
            var pubg = System.Text.Json.Nodes.JsonNode.Parse(cmd.ExecuteScalar()?.ToString() ?? "{}")!.AsObject();
            Assert(pubg["resolution"]!.GetValue<int>() == 1, $"900p should map to PUBG resolution=1, got {pubg["resolution"]}");
            Assert(!pubg.ContainsKey("render_quality"), "Auto quality must omit render_quality");
        }

        // Manual clarity gear override: 1080p base + explicit 2K Quality gear must enlarge to 2560x1440 (16:9).
        var disp3 = new DisplayProfile { Width = 1920, Height = 1080, MatchFps = 60, ClarityGear = 2 };
        Assert(dbSvc.ApplyDisplaySettings(disp3, out var note4), $"Manual clarity gear apply failed: {note4}");
        using (var conn = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={dbPath}"))
        {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT value FROM configs WHERE key = 'androws.com.tencent.ig.local_user_config'";
            var json = System.Text.Json.Nodes.JsonNode.Parse(cmd.ExecuteScalar()?.ToString() ?? "{}")!.AsObject();
            Assert(json["clarity"]!.GetValue<int>() == 2, $"Explicit 2K clarity gear must write clarity=2, got {json["clarity"]}");
            Assert(json["user_select_clarity"]!.GetValue<bool>(), "user_select_clarity must stay true");
            Assert(json["landscape_render_wnd_size"]![0]!.GetValue<int>() == 2560 && json["landscape_render_wnd_size"]![1]!.GetValue<int>() == 1440,
                $"Manual 2K gear must enlarge render size to 2560x1440, got {json["landscape_render_wnd_size"]}");
            Assert(json["resolution"]![0]!.GetValue<int>() == 2560 && json["resolution"]![1]!.GetValue<int>() == 1440,
                "Manual 2K gear must write explicit resolution 2560x1440");
            Assert(json["landscape_size"]![0]!.GetValue<int>() == 2560 && json["landscape_size"]![1]!.GetValue<int>() == 1440,
                "Manual 2K gear must write landscape_size 2560x1440");
            cmd.CommandText = "SELECT value FROM configs WHERE key = 'gameloop.game_display.profile.pubgm_global'";
            var pubg = System.Text.Json.Nodes.JsonNode.Parse(cmd.ExecuteScalar()?.ToString() ?? "{}")!.AsObject();
            Assert(pubg["resolution"]!.GetValue<int>() == 2, $"2K gear must write PUBG resolution=2, got {pubg["resolution"]}");
        }

        // 4K Quality gear on a 4:3 Window canvas (aspect passed explicitly, like unified Apply):
        // must write 3840x2880 explicit resolution, clarity=1, and PUBG Gaming Resolution 2K.
        var disp4 = new DisplayProfile { Width = 1920, Height = 1080, MatchFps = 120, ClarityGear = 1 };
        Assert(dbSvc.ApplyDisplaySettings(disp4, out var note5, applyAspect: false, canvasAspect: 4.0 / 3.0), $"4K gear apply failed: {note5}");
        Assert(note5.Contains("Verified"), $"Expected Verified note for 4K, got: {note5}");
        using (var conn = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={dbPath}"))
        {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT value FROM configs WHERE key = 'androws.com.tencent.ig.local_user_config'";
            var json = System.Text.Json.Nodes.JsonNode.Parse(cmd.ExecuteScalar()?.ToString() ?? "{}")!.AsObject();
            Assert(json["clarity"]!.GetValue<int>() == 1, $"4K gear must write clarity=1, got {json["clarity"]}");
            Assert(json["resolution"]![0]!.GetValue<int>() == 3840 && json["resolution"]![1]!.GetValue<int>() == 2880,
                $"4K 4:3 must write explicit resolution 3840x2880: {json.ToJsonString()}");
            Assert(json["landscape_render_wnd_size"]![0]!.GetValue<int>() == 3840 && json["landscape_render_wnd_size"]![1]!.GetValue<int>() == 2880,
                "4K 4:3 render size mismatch");
            cmd.CommandText = "SELECT value FROM configs WHERE key = 'gameloop.game_display.profile.pubgm_global'";
            var pubg = System.Text.Json.Nodes.JsonNode.Parse(cmd.ExecuteScalar()?.ToString() ?? "{}")!.AsObject();
            Assert(pubg["resolution"]!.GetValue<int>() == 2, $"4K gear must write PUBG resolution=2, got {pubg["resolution"]}");
        }
    });

    Check("GameLoopDisplayMapping uses verified clarity and aspect enums", () =>
    {
        Assert(GameLoopDisplayMapping.ClarityForResolution(3840, 2160) == 1, "4K must be clarity 1");
        Assert(GameLoopDisplayMapping.ClarityForResolution(2560, 1440) == 2, "2K must be clarity 2");
        Assert(GameLoopDisplayMapping.ClarityForResolution(1920, 1080) == 3, "1080p must be clarity 3");
        Assert(GameLoopDisplayMapping.ClarityForResolution(1600, 900) == 4, "900p must be clarity 4");
        Assert(GameLoopDisplayMapping.ClarityForResolution(1280, 720) == 5, "720p must be clarity 5");
        Assert(GameLoopDisplayMapping.ClarityForResolution(2388, 1668) == 0, "Custom size must be clarity 0");

        Assert(GameLoopDisplayMapping.AspectFor("off") == (5, false), "Off must be 16:9 (5) and not user-selected");
        Assert(GameLoopDisplayMapping.AspectFor("ipad-4-3") == (4, true), "4:3 must be aspect 4");
        Assert(GameLoopDisplayMapping.AspectFor("ipad-pro-11") == (3, true), "iPad Pro 11 must be 3:2 (3)");
        Assert(GameLoopDisplayMapping.AspectFor("tablet-16-10") == (2, true), "16:10 must be aspect 2");
        Assert(GameLoopDisplayMapping.AspectFor("ultrawide-21-9") == (1, true), "21:9 must be aspect 1");
        Assert(GameLoopDisplayMapping.NormalizeAspectId("iPad Air / Mini - 4:3 (1920×1440)") == "ipad-4-3", "Legacy iPad label must normalize");

        Assert(Math.Abs(GameLoopDisplayMapping.AspectRatioFor("off") - 16.0 / 9.0) < 1e-9, "Off aspect ratio should be 16:9");
        Assert(Math.Abs(GameLoopDisplayMapping.AspectRatioFor("ipad-4-3") - 4.0 / 3.0) < 1e-9, "iPad 4:3 aspect ratio wrong");
        Assert(Math.Abs(GameLoopDisplayMapping.AspectRatioFor("ipad-pro-11") - 1.5) < 1e-9, "iPad Pro 11 aspect ratio wrong");
        Assert(Math.Abs(GameLoopDisplayMapping.AspectRatioFor("tablet-16-10") - 1.6) < 1e-9, "16:10 aspect ratio wrong");
        Assert(Math.Abs(GameLoopDisplayMapping.AspectRatioFor("ultrawide-21-9") - 21.0 / 9.0) < 1e-9, "21:9 aspect ratio wrong");
        Assert(Math.Abs(GameLoopDisplayMapping.AspectRatioFor(null) - 16.0 / 9.0) < 1e-9, "Unknown mode must default to 16:9");

        Assert(GameLoopDisplayMapping.TargetDimensions(2, 1920, 1080, 16.0 / 9.0) == (2560, 1440), "2K on 16:9 must stay 2560x1440");
        Assert(GameLoopDisplayMapping.TargetDimensions(2, 1920, 1080, 4.0 / 3.0) == (2560, 1920), "2K on 4:3 must be 2560x1920");
        Assert(GameLoopDisplayMapping.TargetDimensions(1, 1920, 1080, 4.0 / 3.0) == (3840, 2880), "4K on 4:3 must be 3840x2880");
        Assert(GameLoopDisplayMapping.TargetDimensions(1, 1920, 1080, 16.0 / 9.0) == (3840, 2160), "4K on 16:9 must be 3840x2160");
        Assert(GameLoopDisplayMapping.TargetDimensions(2, 1920, 1080, 16.0 / 10.0) == (2560, 1600), "2K on 16:10 must be 2560x1600");
        Assert(GameLoopDisplayMapping.TargetDimensions(2, 1920, 1080, 3.0 / 2.0) == (2560, 1706), "2K on 3:2 must be 2560x1706");
        Assert(GameLoopDisplayMapping.TargetDimensions(2, 1920, 1080, 21.0 / 9.0) == (2560, 1098), "2K on 21:9 must be 2560x1098");
        Assert(GameLoopDisplayMapping.TargetDimensions(0, 1440, 1080, 4.0 / 3.0) == (1440, 1080), "Matched base size must be preserved");
        Assert(GameLoopDisplayMapping.TargetDimensions(0, 1600, 900, 4.0 / 3.0) == (1600, 1200), "Base size must adapt to canvas aspect");
    });

    Check("PUBG per-game profile mapping covers Auto/Smooth/Balanced/HD and resolutions", () =>
    {
        Assert(GameLoopDisplayMapping.PubgRenderQuality(GraphicsQuality.Auto) == null, "Auto must omit render_quality");
        Assert(GameLoopDisplayMapping.PubgRenderQuality(GraphicsQuality.Smooth) == 0, "Smooth must be 0");
        Assert(GameLoopDisplayMapping.PubgRenderQuality(GraphicsQuality.Balanced) == 1, "Balanced must be 1");
        Assert(GameLoopDisplayMapping.PubgRenderQuality(GraphicsQuality.HD) == 2, "HD must be 2");
        Assert(GameLoopDisplayMapping.PubgResolutionFor(1280, 720) == 0, "720p must be 0");
        Assert(GameLoopDisplayMapping.PubgResolutionFor(1280, 960) == 0, "4:3 960 class must be 0");
        Assert(GameLoopDisplayMapping.PubgResolutionFor(1440, 1080) == 1, "1440x1080 must be HD 1080P (1), not 720P");
        Assert(GameLoopDisplayMapping.PubgResolutionFor(1600, 900) == 1, "1600x900 must be HD 1080P (1)");
        Assert(GameLoopDisplayMapping.PubgResolutionFor(1920, 1080) == 1, "1080p must be 1");
        Assert(GameLoopDisplayMapping.PubgResolutionFor(2560, 1440) == 2, "2K must be 2");
        Assert(GameLoopDisplayMapping.PubgResolutionFor(2560, 1920) == 2, "2K 4:3 must be 2");
        Assert(GameLoopDisplayMapping.PubgResolutionFor(3840, 2160) == 2, "4K must fall back to 2K (2)");
        Assert(GameLoopDisplayMapping.PubgResolutionFor(3840, 2880) == 2, "4K 4:3 must be 2");
        Assert(GameLoopDisplayMapping.PubgResolutionForProfile(1, 1920, 1080) == 2, "4K gear must write 2K Gaming Resolution");
        Assert(GameLoopDisplayMapping.PubgResolutionForProfile(2, 1920, 1080) == 2, "2K gear must write 2K Gaming Resolution");
        Assert(GameLoopDisplayMapping.PubgResolutionForProfile(5, 1920, 1080) == 0, "720p gear must write SD 720P");
        Assert(GameLoopDisplayMapping.PubgResolutionForProfile(0, 1920, 1080) == 1, "Auto gear must follow base resolution");
    });

    Check("DisplayProfile.Normalize separates iPad aspect from render resolution", () =>
    {
        var p = new DisplayProfile
        {
            Width = 2560,
            Height = 1440,
            IpadViewMode = "iPad Pro 12.9\" - 4:3 (2560×1920)",
            Quality = (GraphicsQuality)3, // old serialized HDR value must become HD
            InGameGraphicsTarget = "hdr"
        };
        p.Normalize();
        Assert(p.Width == 2560 && p.Height == 1440, "Aspect normalization must not touch render resolution");
        Assert(p.IpadViewMode == "ipad-4-3", $"Unexpected aspect id: {p.IpadViewMode}");
        Assert(p.Quality == GraphicsQuality.HD, $"Legacy HDR value must normalize to HD, got {p.Quality}");
        Assert(p.InGameGraphicsTarget == "HDR", $"In-game target normalization failed: {p.InGameGraphicsTarget}");
    });

    Check("GameLoop direct launch args & process list cover GLABox and service", () =>
    {
        Assert(GameLoopDetector.BuildDirectLaunchArgs("com.tencent.ig", "GameLoopEmulator.exe")
            == "--from \"2\" --launch-pkg-name \"com.tencent.ig\" --launch-proc-name \"GameLoopEmulator.exe\"",
            "Direct launch args mismatch");
        var info = new GameLoopInstallInfo { Detected = true, EmulatorExe = @"C:\GL\GameLoopEmulator.exe" };
        Assert(GameLoopDetector.DirectLaunchArgsFor(PresetCatalog.GameTargets[0], info)
            == "--from \"2\" --launch-pkg-name \"com.tencent.ig\" --launch-proc-name \"GameLoopEmulator.exe\"",
            "DirectLaunchArgsFor mismatch");
        var names = GameLoopDetector.KnownProcessNames;
        foreach (var required in new[] { "GameLoopService", "GLABoxSVC", "GLABoxHeadless", "GLABoxManage", "GameLoopEmulator" })
            Assert(names.Contains(required, StringComparer.OrdinalIgnoreCase), $"Missing process name: {required}");
        Assert(GameLoopDetector.GetGameIconPath("com.example.doesnotexist") == null, "Missing game icon should return null");
    });

    Check("BoostLabService high-resolution timer toggle runs safely", () =>
    {
        BoostLabService.SetHighResolutionTimer(true);
        BoostLabService.SetHighResolutionTimer(false);
    });

    Check("DisplayConfigService.MapGameLoop7RenderMode matches GameLoop 7 log evidence", () =>
    {
        Assert(DisplayConfigService.MapGameLoop7RenderMode(RenderApi.Auto) == 0, "Auto must map to 0");
        Assert(DisplayConfigService.MapGameLoop7RenderMode(RenderApi.OpenGLPlus) == 1, "OpenGLPlus must map to 1 (GameLoop logs RenderMode=1 => opengl)");
        Assert(DisplayConfigService.MapGameLoop7RenderMode(RenderApi.Vulkan) == 2, "Vulkan must map to 2");
    });

    Check("LocalizationService has 100% EN/AR key parity", () =>
    {
        var L = new LocalizationService();
        var enMissingInAr = L.EnglishKeys.Except(L.ArabicKeys).ToList();
        var arMissingInEn = L.ArabicKeys.Except(L.EnglishKeys).ToList();
        Assert(enMissingInAr.Count == 0, $"Keys missing in AR: {string.Join(", ", enMissingInAr)}");
        Assert(arMissingInEn.Count == 0, $"Keys missing in EN: {string.Join(", ", arMissingInEn)}");
        L.SetLanguage("ar");
        Assert(L.IsRtl && L["Nav.Home"] == "الرئيسية", "Arabic switch failed");
        L.SetLanguage("en");
        Assert(!L.IsRtl && L["Nav.Home"] == "Home", "English switch failed");
    });

    Check("PresetCatalog recommends valid profiles & keymap coordinates", () =>
    {
        var low = PresetCatalog.RecommendDisplayProfile(4, 2);
        var high = PresetCatalog.RecommendDisplayProfile(32, 16);
        Assert(low.Width == 1280 && high.Width == 2560, "Recommendation tiers unexpected");
        var km = PresetCatalog.CreateKeymapPreset(2560, 1440, "2K");
        Assert(km.Bindings.Count >= 10 && km.Bindings.All(b => b.XPercent is >= 0 and <= 100 && b.YPercent is >= 0 and <= 100),
            "Keymap binding coords out of bounds");
    });

    Check("HardwareTelemetryService captures valid live memory sample", () =>
    {
        var svc = new HardwareTelemetryService();
        var s = svc.CaptureSample();
        Assert(s.RamTotalGb > 0 && s.RamUsedPercent is >= 0 and <= 100, "Invalid memory telemetry");
        Assert(s.TemperatureC == null, "Safe mode must not fabricate kernel temperature readings");
    });

    Check("Keymap parser extracts exact SolutionName and SolutionID", () =>
    {
        var content = "<KeyMapFileData><Screenshot><RawData>AQID</RawData></Screenshot>" +
                      "<Item><KeyMapSolution SolutionID=\"778899\" SolutionName=\"My iPad Layout\"><Key/></KeyMapSolution></Item></KeyMapFileData>";
        var parsed = GameLoopKeymapImportService.ParseKeymapContent(content, 123);
        Assert(parsed.SolutionId == "778899", $"Wrong id: {parsed.SolutionId}");
        Assert(parsed.SolutionName == "My iPad Layout", $"Wrong name: {parsed.SolutionName}");
        Assert(parsed.Screenshot.Length == 3, "Screenshot bytes not decoded");
        Assert(!parsed.SolutionName.Contains("SolutionName"), "Name must not include attribute markup");
    });

    Check("GameLoopKeymapImportService imports keymap atomically with backup and verification", () =>
    {
        var dbPath = Path.Combine(tempRoot, "KeymapConfigs.db");
        using (var conn = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={dbPath}"))
        {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "CREATE TABLE configs (id INTEGER PRIMARY KEY, key TEXT, value TEXT, encrypt INTEGER, json_data TEXT);";
            cmd.ExecuteNonQuery();
            cmd.CommandText = "CREATE TABLE key_map_configs_cache_official (key TEXT PRIMARY KEY, value0 TEXT, value1 TEXT);";
            cmd.ExecuteNonQuery();
            cmd.CommandText = "CREATE TABLE key_map_screenshot (pkg_name TEXT, mode_id TEXT, solution_id TEXT, pic BLOB);";
            cmd.ExecuteNonQuery();
            cmd.CommandText = "CREATE TABLE key_map_aux_setting (pkg_name TEXT PRIMARY KEY, tips INTEGER, remark INTEGER);";
            cmd.ExecuteNonQuery();
            cmd.CommandText = "INSERT INTO key_map_configs_cache_official (key, value0, value1) VALUES ('keymap_mode.unlogin.com.tencent.ig.5', '{\"modeId\":5,\"solutions\":{\"1\":{\"solutionId\":\"1\"}}}', '0');";
            cmd.ExecuteNonQuery();
        }
        var file = Path.Combine(tempRoot, "ready.xml");
        File.WriteAllText(file,
            "<KeyMapFileData><Screenshot><RawData>AQIDBA==</RawData></Screenshot>" +
            "<KeyMapSolution SolutionID=\"424242\" SolutionName=\"Pro Layout\"><Key/></KeyMapSolution></KeyMapFileData>");

        var res = GameLoopKeymapImportService.ImportReadyKeymap(file, dbPath);
        Assert(res.Success, $"Import failed: {res.Message}");
        Assert(res.SolutionName == "Pro Layout", "Imported name mismatch");
        Assert(File.Exists(dbPath + ".nitrotac.bak"), "Configs.db safety backup was not created");

        using (var conn = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={dbPath}"))
        {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT value0 FROM key_map_configs_cache_official WHERE key = 'keymap_mode.unlogin.com.tencent.ig.5';";
            var modeJson = cmd.ExecuteScalar()?.ToString() ?? "";
            Assert(modeJson.Contains("424242") && modeJson.Contains("\"1\""), "Solutions map must merge and keep existing entries");
            cmd.CommandText = "SELECT COUNT(*) FROM key_map_screenshot WHERE pkg_name = 'com.tencent.ig' AND solution_id = '424242';";
            Assert(Convert.ToInt32(cmd.ExecuteScalar()) == 1, "Screenshot row missing");
        }
    });

    Check("StorageBackupService integrity check detects modified file content", () =>
    {
        var store = new JsonStore(Path.Combine(tempRoot, "verify-store"));
        var svc = new StorageBackupService(store);
        var src = Path.Combine(tempRoot, "verify-src");
        Directory.CreateDirectory(src);
        File.WriteAllText(Path.Combine(src, "data.bin"), "original-content");
        var rec = svc.CreateBackupAsync(src, Path.Combine(tempRoot, "verify-backups"), "verify", "test").GetAwaiter().GetResult();
        Assert(StorageBackupService.VerifyBackupIntegrity(rec), "Fresh backup should verify");
        File.WriteAllText(Path.Combine(rec.BackupPath, "data.bin"), "tampered-content");
        Assert(!StorageBackupService.VerifyBackupIntegrity(rec), "Modified file content must fail integrity check");
    });

    Check("BoostLabService.CleanCache refuses unsafe root folders", () =>
    {
        var unsafeDir = Path.Combine(tempRoot, "precious-data");
        Directory.CreateDirectory(unsafeDir);
        var file = Path.Combine(unsafeDir, "keep.txt");
        File.WriteAllText(file, "keep");
        var (deleted, _, _) = BoostLabService.CleanCache(unsafeDir);
        Assert(deleted == 0 && File.Exists(file), "Unsafe folder must not be cleaned");
    });

    Check("Legacy DirectXPlus renderer normalizes to OpenGLPlus and never emits its own registry value", () =>
    {
        var dx = DisplayConfigService.MapGameLoop7RenderMode(RenderApi.DirectXPlus);
        var ogl = DisplayConfigService.MapGameLoop7RenderMode(RenderApi.OpenGLPlus);
        var vk = DisplayConfigService.MapGameLoop7RenderMode(RenderApi.Vulkan);
        Assert(dx == ogl, "Legacy DirectXPlus must fall back to OpenGL (GameLoop 7 has no DirectX renderer)");
        Assert(ogl != vk, "OpenGL and Vulkan values must be distinct");

        var p = new DisplayProfile { RenderApi = RenderApi.DirectXPlus };
        p.Normalize();
        Assert(p.RenderApi == RenderApi.OpenGLPlus, $"Normalize must migrate DirectXPlus -> OpenGLPlus, got {p.RenderApi}");
        Assert(PresetCatalog.DisplayPresets.All(preset => preset.RenderApi != RenderApi.DirectXPlus),
            "No display preset may use the removed DirectX renderer");
    });

    Check("DisplayConfigService migrates stale saved profile to its preset geometry (HDR 2K)", () =>
    {
        var store = new JsonStore(Path.Combine(tempRoot, "stale-profile"));
        var stale = """
        {"id":"hdr-2k-120","name":"HDR 120 FPS · 2K","width":1920,"height":1080,"ipadViewMode":"off","lobbyFps":60,"matchFps":120,"lobbyGraphics":"Smooth","matchGraphics":"Smooth","renderApi":"OpenGLPlus","quality":"HD","inGameGraphicsTarget":"HDR","sceneScalePercent":100,"dpi":320,"antiAliasing":2,"fsrEnabled":true,"fsrSharpnessPercent":50,"contrastPercent":50,"saturationPercent":50,"overlayEnabled":true,"windowsHighPerfGpu":true}
        """;
        File.WriteAllText(store.GetPath("display_profile.json"), stale);

        var svc = new DisplayConfigService(store);
        var p = svc.LoadProfile();
        Assert(p.Width == 2560 && p.Height == 1440, $"Stale HDR 2K profile must migrate to 2560x1440, got {p.Width}x{p.Height}");
        Assert(p.RenderApi == RenderApi.Vulkan, $"Stale OpenGL+ must be rehydrated to the preset's Vulkan renderer, got {p.RenderApi}");
        Assert(p.InGameGraphicsTarget == "HDR" && p.InGameFrameRateTarget == "Extreme+" && p.MatchFps == 120 && p.Quality == GraphicsQuality.HD,
            "HDR target / Extreme+ / 120 FPS / HD lost during migration");

        var resaved = store.Load("display_profile.json", () => new DisplayProfile());
        Assert(resaved.SchemaVersion == DisplayProfile.CurrentSchemaVersion,
            $"Migrated profile must be re-saved with current schema version, got {resaved.SchemaVersion}");
    });

    Check("GameLoopDetector.IsUsableOverride rejects empty/stale folders and accepts real installs", () =>
    {
        var stale = Path.Combine(tempRoot, "FakeGL2", "Application", "7.0.192.0");
        Directory.CreateDirectory(Path.Combine(stale, "logs"));
        Assert(!GameLoopDetector.IsUsableOverride(stale), "Folder without GameLoop executables must be rejected");
        Assert(!GameLoopDetector.IsUsableOverride(Path.Combine(tempRoot, "does-not-exist")), "Missing folder must be rejected");

        var real = Path.Combine(tempRoot, "FakeGL3", "Application", "7.0.209.0");
        Directory.CreateDirectory(real);
        File.WriteAllText(Path.Combine(real, "GameLoopEmulator.exe"), "stub");
        Assert(GameLoopDetector.IsUsableOverride(real), "Folder containing GameLoopEmulator.exe must be accepted");
    });

    Check("GameLoopLogVerifier parses GameLoop 7 log and reports verified / warning", () =>
    {
        var logDir = Path.Combine(tempRoot, "FakeGL4", "logs");
        Directory.CreateDirectory(logDir);
        var logFile = Path.Combine(logDir, "GameLoopEmulator.log");
        File.WriteAllText(logFile, "12-23 09:00:00.000 old session\n");
        var install = new GameLoopInstallInfo { Detected = true, RootPath = Path.Combine(tempRoot, "FakeGL4") };
        var found = GameLoopLogVerifier.FindLogFile(install);
        Assert(found != null && found.EndsWith("GameLoopEmulator.log"), "Log file not found");

        var offset = GameLoopLogVerifier.CaptureOffset(found);
        File.AppendAllText(logFile,
            "12-23 09:35:42.509 [1.1](info)[androws.maincontroller] [MainController::Init] [Msg]: setting graphic render_mode: opengl\n" +
            "12-23 09:35:43.255 [1.1](info)[default] [androws::emulator::GetRenderType] [Msg]: render user setting is opengl. GetRenderType ret. using OpenGL\n" +
            "12-23 09:35:52.472 [1.1](info)[androws.maincontroller] [Msg]: IsAppUseResolutionGear user_select_clarity is true,  clarity: 3\n" +
            "12-23 09:35:52.472 [1.1](info)[androws.launchapp] [Msg]: create virtual display by grear: pkg_name [ com.tencent.ig ], width [ 1920 ], height [ 1080 ], dpi [ 320 ], dpi_scale [ 100 ], force_desktop_mode [ 0 ]  vm_screen_inch: 6.88  radio: 1.77778\n");

        var snap = GameLoopLogVerifier.ParseNewContent(found!, offset ?? 0);
        Assert(snap.Clarity == 3 && snap.Width == 1920 && snap.Height == 1080 && snap.Dpi == 320, "Virtual display parse mismatch");
        Assert(snap.Renderer == "OpenGL", $"Renderer parse mismatch: {snap.Renderer}");

        var okProfile = new DisplayProfile { Width = 1920, Height = 1080, RenderApi = RenderApi.OpenGLPlus };
        var okMsg = GameLoopLogVerifier.VerifyAsync(install, okProfile, offset, rtl: false, timeoutMs: 500)
            .GetAwaiter().GetResult();
        Assert(okMsg.Contains("verified", StringComparison.OrdinalIgnoreCase), $"Expected verified message, got: {okMsg}");

        var badProfile = new DisplayProfile { Width = 2560, Height = 1440, RenderApi = RenderApi.Vulkan };
        var badMsg = GameLoopLogVerifier.VerifyAsync(install, badProfile, offset, rtl: false, timeoutMs: 500)
            .GetAwaiter().GetResult();
        Assert(badMsg.Contains("warning", StringComparison.OrdinalIgnoreCase), $"Expected warning message, got: {badMsg}");
    });

    Check("DisplayProfile in-game target/frame-rate normalizers match PUBG menu names", () =>
    {
        Assert(DisplayProfile.NormalizeInGameTarget("hdr") == "HDR", "case-insensitive HDR failed");
        Assert(DisplayProfile.NormalizeInGameTarget("Super Smooth") == "Super Smooth", "Super Smooth failed");
        Assert(DisplayProfile.NormalizeInGameTarget("extreme hdr") == "Extreme HDR", "Extreme HDR failed");
        Assert(DisplayProfile.NormalizeInGameTarget("Ultra HD") == "Ultra HDR", "legacy Ultra HD alias failed");
        Assert(DisplayProfile.NormalizeInGameTarget("nonsense") == "Auto", "invalid target must fall back to Auto");
        Assert(DisplayProfile.NormalizeInGameFrameRateTarget("extreme+") == "Extreme+", "Extreme+ failed");
        Assert(DisplayProfile.NormalizeInGameFrameRateTarget("ultra extreme") == "Ultra Extreme", "Ultra Extreme failed");
        Assert(DisplayProfile.NormalizeInGameFrameRateTarget("Power Saving") == "Power Saving", "Power Saving failed");
        Assert(DisplayProfile.NormalizeInGameFrameRateTarget("144") == "Auto", "invalid frame rate must fall back to Auto");
        Assert(DisplayProfile.IsHighTierInGameTarget("HDR") && DisplayProfile.IsHighTierInGameTarget("Ultra HDR")
            && DisplayProfile.IsHighTierInGameTarget("Extreme HDR"), "high-tier detection failed");
        Assert(!DisplayProfile.IsHighTierInGameTarget("HD") && !DisplayProfile.IsHighTierInGameTarget("Auto"), "HD/Auto must not be high-tier");
    });

    Check("PresetCatalog in-game targets stay inside PUBG menu lists (HDR preset uses Vulkan)", () =>
    {
        foreach (var preset in PresetCatalog.DisplayPresets)
        {
            Assert(DisplayProfile.InGameGraphicsOptions.Contains(preset.InGameGraphicsTarget),
                $"Preset {preset.Id} has invalid in-game graphics target: {preset.InGameGraphicsTarget}");
            Assert(DisplayProfile.InGameFrameRateOptions.Contains(preset.InGameFrameRateTarget),
                $"Preset {preset.Id} has invalid in-game frame rate target: {preset.InGameFrameRateTarget}");
            Assert(preset.RenderApi != RenderApi.DirectXPlus, $"Preset {preset.Id} still uses legacy DirectXPlus");
            Assert(preset.InGameGraphicsTarget != "Ultra HD", $"Preset {preset.Id} uses legacy Ultra HD label");
        }
        var hdr = PresetCatalog.DisplayPresets.First(p => p.Id == "hdr-2k-120");
        Assert(hdr.RenderApi == RenderApi.Vulkan && hdr.InGameGraphicsTarget == "HDR" && hdr.InGameFrameRateTarget == "Extreme+",
            "HDR preset must combine Vulkan + HDR + Extreme+");
    });

    Check("PcCheckService score is weighted by check importance", () =>
    {
        var checks = new List<NitroTac.Core.Models.HealthCheckItem>
        {
            new() { Id = "ram-total", Status = NitroTac.Core.Models.CheckStatus.Fail, Weight = 3 },
            new() { Id = "mouse-accel", Status = NitroTac.Core.Models.CheckStatus.Pass, Weight = 1 }
        };
        var score = PcCheckService.CalculateScore(checks);
        Assert(score == 40, $"Expected weighted score 40, got {score}");
    });

    Check("SessionGuard restores only tweaks it actually changed", () =>
    {
        var store = new JsonStore(Path.Combine(tempRoot, "guard-store"));
        var journal = new NitroTac.Core.Models.SessionSnapshot
        {
            IsActive = true,
            TimerChanged = true,
            PowerPlanChanged = false,
            OriginalPowerPlanGuid = null,
            AppliedTweaks = ["1ms high-resolution Windows timer"]
        };
        store.Save("session_guard_journal.json", journal);
        var guard = new SessionGuardService(store);
        BoostLabService.SetHighResolutionTimer(true);
        var summary = guard.StopAndRestore();
        Assert(!guard.IsRunning && !BoostLabService.IsHighResolutionTimerActive, "Timer must be released on restore");
        Assert(summary.Contains("system timer"), $"Unexpected restore summary: {summary}");
        var after = guard.LoadPendingSession();
        Assert(after is { Restored: true, IsActive: false }, "Journal not marked restored");
    });

    Check("ProcessRunner captures stdout/stderr and kills hung processes on timeout", () =>
    {
        var ok = ProcessRunner.Run("cmd.exe", "/c echo hello-nitro", 5000);
        Assert(ok.Succeeded && ok.StdOut.Contains("hello-nitro"), $"stdout capture failed: {ok.Combined}");

        var sw = System.Diagnostics.Stopwatch.StartNew();
        var timed = ProcessRunner.Run("cmd.exe", "/c ping -n 10 127.0.0.1 >nul", 400);
        sw.Stop();
        Assert(timed.TimedOut && !timed.Succeeded && timed.ExitCode == -2, $"Hung process must time out, got exit={timed.ExitCode}");
        Assert(sw.ElapsedMilliseconds < 6000, $"Timeout kill took too long: {sw.ElapsedMilliseconds} ms");

        var missing = ProcessRunner.Run("nitro-definitely-missing-binary.exe", "", 1000);
        Assert(!missing.Succeeded && missing.ExitCode == -1 && !missing.TimedOut, "Missing executable must fail cleanly");
    });

    Check("GameLoopKeymapImportService seeds bundled keymap once on first install", () =>
    {
        var bundle = Path.Combine(tempRoot, "bundle", "com.tencent.ig.keymap.xml");
        Directory.CreateDirectory(Path.GetDirectoryName(bundle)!);
        File.WriteAllText(bundle, "<KeyMapFileData/>");
        var target = Path.Combine(tempRoot, "seed-keymaps");
        Assert(GameLoopKeymapImportService.SeedBundledKeymapIfNeeded(bundle, target), "First seed must copy the bundled keymap");
        Assert(File.Exists(Path.Combine(target, GameLoopKeymapImportService.BundledKeymapFileName)), "Seeded keymap file missing");
        Assert(!GameLoopKeymapImportService.SeedBundledKeymapIfNeeded(bundle, target), "Second seed must be a no-op");
        Assert(!GameLoopKeymapImportService.SeedBundledKeymapIfNeeded(Path.Combine(tempRoot, "missing.xml"), Path.Combine(tempRoot, "seed2")),
            "Missing bundle must not seed anything");
    });

    Check("GameLoopLogVerifier parses gl_extra_data injection and verifies/warns honestly", () =>
    {
        var installDir = Path.Combine(tempRoot, "FakeGL5");
        var logDir = Path.Combine(installDir, "logs");
        Directory.CreateDirectory(logDir);
        var logFile = Path.Combine(logDir, "GameLoopEmulator.log");
        File.WriteAllText(logFile,
            "12-23 10:00:00.000 [1.1](info)[androws.launchapp] [Msg]: gl_extra_data: {\"contentscale\":\"1.55\",\"renderqualitylevel\":\"2\"}\n" +
            "12-23 10:00:01.000 [1.1](info)[default] [Msg]: success quality=2, scale=1.55, fps=120\n" +
            "12-23 10:00:02.000 [1.1](info)[androws.maincontroller] [Msg]: IsAppUseResolutionGear user_select_clarity is true,  clarity: 2\n" +
            "12-23 10:00:03.000 [1.1](info)[androws.maincontroller] [Msg]: create virtual display by grear: pkg_name [ com.tencent.ig ], width [ 2560 ], height [ 1440 ], dpi [ 320 ], dpi_scale [ 100 ], force_desktop_mode [ 0 ]\n" +
            "12-23 10:00:04.000 [1.1](info)[androws::emulator::GetRenderType] [Msg]: render user setting is vulkan. GetRenderType ret. using Vulkan\n");

        var snap = GameLoopLogVerifier.ParseNewContent(logFile, 0);
        Assert(snap.Clarity == 2 && snap.RenderQualityLevel == 2, $"clarity/renderqualitylevel parse mismatch: {snap}");
        Assert(snap.ContentsScale is > 1.5 and < 1.6, $"contentscale parse mismatch: {snap}");
        Assert(snap.GuestQuality == 2 && snap.GuestFps == 120 && snap.Renderer == "Vulkan", $"guest injection parse mismatch: {snap}");

        var install = new GameLoopInstallInfo { Detected = true, RootPath = installDir };
        var hdProfile = new DisplayProfile { Width = 2560, Height = 1440, RenderApi = RenderApi.Vulkan, Quality = GraphicsQuality.HD };
        var okMsg = GameLoopLogVerifier.VerifyAsync(install, hdProfile, 0, rtl: false, timeoutMs: 300).GetAwaiter().GetResult();
        Assert(okMsg.Contains("verified", StringComparison.OrdinalIgnoreCase), $"Expected verified message, got: {okMsg}");
        Assert(okMsg.Contains("Active.sav", StringComparison.Ordinal), "Verification must state in-game Active.sav targeting is manual");

        var smoothProfile = new DisplayProfile { Width = 2560, Height = 1440, RenderApi = RenderApi.Vulkan, Quality = GraphicsQuality.Smooth };
        var warnMsg = GameLoopLogVerifier.VerifyAsync(install, smoothProfile, 0, rtl: false, timeoutMs: 300).GetAwaiter().GetResult();
        Assert(warnMsg.Contains("warning", StringComparison.OrdinalIgnoreCase), $"Quality mismatch must warn, got: {warnMsg}");
    });

    Check("GameLoopLogVerifier verifies requested 2K/4:3 display despite lower desktop max-clarity hint", () =>
    {
        // Real shape of the GameLoop 7 log on a 1440×1080 desktop with 2K requested:
        // MainWindow::FirstShow logs current clarity "2k" and max clarity "720p", yet the
        // virtual display was created at 2560×1440 — that must verify, mentioning the hint.
        var installDir = Path.Combine(tempRoot, "FakeGL6");
        var logDir = Path.Combine(installDir, "logs");
        Directory.CreateDirectory(logDir);
        var logFile = Path.Combine(logDir, "GameLoopEmulator.log");
        File.WriteAllText(logFile,
            "12-23 10:05:00.000 [1.1](info)[default] [Msg]: IsAppUseResolutionGear user_select_clarity is true,  clarity: 2\n" +
            "12-23 10:05:00.100 [1.1](info)[androws.maincontroller] [Msg]: create virtual display by grear: pkg_name [ com.tencent.ig ], width [ 2560 ], height [ 1440 ], dpi [ 320 ], dpi_scale [ 100 ], force_desktop_mode [ 0 ]\n" +
            "12-23 10:05:01.000 [1.1](info)[androws.ui] [Msg]: [MainWindow::FirstShow] user_select_clarity is true. current clarity: \"2k\"  max clarity: \"720p\"\n");
        var snap = GameLoopLogVerifier.ParseNewContent(logFile, 0);
        Assert(snap.CurrentClarityGear == 2 && snap.MaxClarityGear == 5,
            $"Clarity gear parse mismatch: current={snap.CurrentClarityGear}, max={snap.MaxClarityGear}");
        Assert(snap.Clarity == 2 && snap.Width == 2560 && snap.Height == 1440, "Legacy clarity/display fields must still parse");

        var install = new GameLoopInstallInfo { Detected = true, RootPath = installDir };
        var twoK = new DisplayProfile { Width = 2560, Height = 1440, RenderApi = RenderApi.Vulkan };
        var ok = GameLoopLogVerifier.VerifyAsync(install, twoK, 0, rtl: false, timeoutMs: 300).GetAwaiter().GetResult();
        Assert(ok.Contains("GameLoop log verified", StringComparison.OrdinalIgnoreCase), $"Requested 2K session must verify, got: {ok}");
        Assert(ok.Contains("2560x1440", StringComparison.Ordinal) && ok.Contains("2560×1440", StringComparison.Ordinal),
            $"Verified message must state the 2560×1440 virtual display, got: {ok}");
        Assert(ok.Contains("max clarity", StringComparison.OrdinalIgnoreCase) && ok.Contains("720p", StringComparison.OrdinalIgnoreCase),
            $"Desktop max-clarity hint must be mentioned as a note, got: {ok}");
        Assert(ok.Contains("Active.sav", StringComparison.Ordinal), "Verification must state in-game Active.sav targeting is manual");

        var arOk = GameLoopLogVerifier.VerifyAsync(install, twoK, 0, rtl: true, timeoutMs: 300).GetAwaiter().GetResult();
        Assert(arOk.Contains("تحقق من سجل") && arOk.Contains("720p"),
            $"Arabic verified message must include the desktop note: {arOk}");

        // 2K with a 4:3 Window canvas (iPad 1440×1080 perspective): virtual display must be 2560×1920.
        var install43 = Path.Combine(tempRoot, "FakeGL6_43");
        Directory.CreateDirectory(Path.Combine(install43, "logs"));
        File.WriteAllText(Path.Combine(install43, "logs", "GameLoopEmulator.log"),
            "12-23 10:06:00.000 [1.1](info)[default] [Msg]: IsAppUseResolutionGear user_select_clarity is true,  clarity: 2\n" +
            "12-23 10:06:00.100 [1.1](info)[androws.maincontroller] [Msg]: create virtual display by grear: pkg_name [ com.tencent.ig ], width [ 2560 ], height [ 1920 ], dpi [ 320 ], dpi_scale [ 100 ], force_desktop_mode [ 0 ]\n" +
            "12-23 10:06:01.000 [1.1](info)[androws.ui] [Msg]: [MainWindow::FirstShow] user_select_clarity is true. current clarity: \"2k\"  max clarity: \"720p\"\n");
        var twoK43 = new DisplayProfile { Width = 2560, Height = 1440, IpadViewMode = "ipad-4-3", RenderApi = RenderApi.Vulkan };
        var ok43 = GameLoopLogVerifier.VerifyAsync(new GameLoopInstallInfo { Detected = true, RootPath = install43 }, twoK43, 0, rtl: false, timeoutMs: 300).GetAwaiter().GetResult();
        Assert(ok43.Contains("GameLoop log verified", StringComparison.OrdinalIgnoreCase) && ok43.Contains("2560x1920", StringComparison.Ordinal),
            $"2K 4:3 session must verify with 2560x1920, got: {ok43}");

        // 4K Quality gear with a supplied 4:3 canvas aspect must expect 3840×2880.
        var install4k = Path.Combine(tempRoot, "FakeGL6_4K43");
        Directory.CreateDirectory(Path.Combine(install4k, "logs"));
        File.WriteAllText(Path.Combine(install4k, "logs", "GameLoopEmulator.log"),
            "12-23 10:07:00.000 [1.1](info)[default] [Msg]: IsAppUseResolutionGear user_select_clarity is true,  clarity: 1\n" +
            "12-23 10:07:00.100 [1.1](info)[androws.maincontroller] [Msg]: create virtual display by grear: pkg_name [ com.tencent.ig ], width [ 3840 ], height [ 2880 ], dpi [ 320 ], dpi_scale [ 100 ], force_desktop_mode [ 0 ]\n");
        var fourK = new DisplayProfile { Width = 1920, Height = 1080, ClarityGear = 1, RenderApi = RenderApi.Vulkan };
        var ok4k = GameLoopLogVerifier.VerifyAsync(new GameLoopInstallInfo { Detected = true, RootPath = install4k }, fourK, 0, rtl: false, timeoutMs: 300, canvasAspect: 4.0 / 3.0).GetAwaiter().GetResult();
        Assert(ok4k.Contains("GameLoop log verified", StringComparison.OrdinalIgnoreCase) && ok4k.Contains("3840x2880", StringComparison.Ordinal),
            $"4K 4:3 session must verify with 3840x2880, got: {ok4k}");
    });

    Check("DisplayConfigService.PreviewDiff ignores removed no-op controls", () =>
    {
        var svc = new DisplayConfigService(new JsonStore(Path.Combine(tempRoot, "diff-store")));
        var a = PresetCatalog.DisplayPresets.First(p => p.Id == "esports-1080p-120").Clone();
        var b = a.Clone();
        b.SceneScalePercent = 75;
        b.FsrEnabled = !a.FsrEnabled;
        b.FsrSharpnessPercent = 10;
        b.ContrastPercent = 80;
        b.SaturationPercent = 20;
        var diffs = svc.PreviewDiff(a, b);
        Assert(diffs.Count == 0, $"Removed controls must not produce diffs, got: {string.Join(", ", diffs.Select(d => d.Key))}");
    });

    Check("PresetCatalog has unique display preset ids", () =>
    {
        var ids = PresetCatalog.DisplayPresets.Select(p => p.Id).ToList();
        Assert(ids.Count == ids.Distinct(StringComparer.OrdinalIgnoreCase).Count(), "Duplicate display preset ids found");
    });

    Check("SystemIntegrationService refuses to disable Windows Firewall", () =>
    {
        var (ok, msg) = SystemIntegrationService.SetFirewallPublicEnabled(false);
        Assert(!ok, "Disabling Windows Firewall must always be refused");
        Assert(msg.Contains("never disables", StringComparison.OrdinalIgnoreCase), $"Unexpected refusal message: {msg}");
    });

    Check("BoostLabService.IsHighPerformancePlan matches by GUID, not by localized name", () =>
    {
        Assert(BoostLabService.IsHighPerformancePlan(BoostLabService.HighPerformanceGuid, "High performance"), "High Performance GUID not recognized");
        Assert(BoostLabService.IsHighPerformancePlan(BoostLabService.UltimatePerformanceGuid, "Ultimate Performance"), "Ultimate Performance GUID not recognized");
        Assert(!BoostLabService.IsHighPerformancePlan(BoostLabService.BalancedGuid, "High performance"),
            "Unknown GUID must not fall back to matching the display name");
    });

    Check("StorageBackupService.FastImport imports only manifest entries with post-copy verification", () =>
    {
        var svc = new StorageBackupService(new JsonStore(Path.Combine(tempRoot, "manifest-store")));
        var src = Path.Combine(tempRoot, "manifest-src");
        Directory.CreateDirectory(src);
        File.WriteAllText(Path.Combine(src, "a.txt"), "alpha");
        File.WriteAllText(Path.Combine(src, "b.txt"), "beta");
        var rec = svc.CreateBackupAsync(src, Path.Combine(tempRoot, "manifest-bkp"), "Manifest", "test").GetAwaiter().GetResult();
        File.WriteAllText(Path.Combine(rec.BackupPath, "unlisted.exe"), "must never be imported");
        var dst = Path.Combine(tempRoot, "manifest-dst");
        var (ok, count, msg) = svc.FastImportAsync(rec, dst).GetAwaiter().GetResult();
        Assert(ok && count == 2, $"Manifest-only import failed: {msg}");
        Assert(msg.Contains("SHA-256", StringComparison.OrdinalIgnoreCase), $"Missing post-copy verification note: {msg}");
        Assert(!File.Exists(Path.Combine(dst, "unlisted.exe")), "Unlisted file must never be imported");
        Assert(File.ReadAllText(Path.Combine(dst, "a.txt")) == "alpha", "Imported content mismatch");

        var overlapOk = true;
        var (overlapRes, _, _) = svc.FastImportAsync(rec, Path.Combine(rec.BackupPath, "sub")).GetAwaiter().GetResult();
        overlapOk = !overlapRes;
        Assert(overlapOk, "Importing into a folder inside the backup root must be refused");
    });

    Check("PubgSaveCodec reads synthetic GVAS and patches values in place", () =>
    {
        var save = BuildSave(2, 4, 2, 2, 1);
        Assert(PubgSaveCodec.TryRead(save, out var values, out var err), "Read failed: " + err);
        Assert(values!.BattleFps == 4 && values.BattleQuality == 2 && values.LobbyFps == 2 && values.LobbyQuality == 2 && values.AutoAdapts && values.HasSeparateConfig,
            "Unexpected initial values: " + values);
        var patch = PubgSaveCodec.Patch(save, 8, 8, 6, 6, clearAutoAdapt: true);
        Assert(patch.Ok, "Patch failed: " + patch.Error);
        Assert(patch.Changes.Count == 5, $"Expected 4 int changes + auto-adapt change, got {patch.Changes.Count}: {string.Join(", ", patch.Changes)}");
        Assert(patch.Data.Length == save.Length, "Patch must not change file length");
        Assert(PubgSaveCodec.TryRead(patch.Data, out var after, out err), "Read-back failed: " + err);
        Assert(after!.BattleFps == 8 && after.BattleQuality == 6 && after.LobbyQuality == 6 && !after.AutoAdapts, "Patched values wrong: " + after);
        var diffBytes = save.Where((b, i) => b != patch.Data[i]).Count();
        Assert(diffBytes == 5, $"Only the 4 ints + auto-adapt byte should differ, got {diffBytes} differing bytes");
        var unchanged = PubgSaveCodec.Patch(BuildSave(8, 8, 6, 6, 0), 8, 8, 6, 6, true);
        Assert(unchanged.Ok && unchanged.Changes.Count == 0, "Identical values must yield zero changes");
    });

    Check("PubgSaveCodec rejects bad input, out-of-range and ambiguous saves", () =>
    {
        Assert(!PubgSaveCodec.TryRead("not a save"u8.ToArray(), out _, out var e1) && e1.Contains("GVAS"), "Non-GVAS should be rejected");
        var save = BuildSave(2, 4, 2, 2, 0);
        Assert(!PubgSaveCodec.Patch(save, 9, null, null, null, false).Ok, "Frame rate 9 must be rejected");
        Assert(!PubgSaveCodec.Patch(save, null, null, 8, null, false).Ok, "Quality 8 must be rejected");
        Assert(!PubgSaveCodec.Patch(save, 0, null, null, null, false).Ok, "Frame rate 0 must be rejected");
        var missing = new byte[] { (byte)'G', (byte)'V', (byte)'A', (byte)'S', 0, 0, 0, 0, 1, 2, 3 };
        Assert(!PubgSaveCodec.TryRead(missing, out _, out var e2) && e2.Contains("has not saved"), "Missing property should be reported as not saved: " + e2);
        var dup = BuildSave(2, 4, 2, 2, 0).Concat(BuildProp("BattleFPS", "IntProperty", BitConverter.GetBytes(6))).ToArray();
        Assert(!PubgSaveCodec.TryRead(dup, out _, out var e3) && e3.Contains("multiple"), "Duplicate record must be rejected: " + e3);
        var bareHeader = "GVAS"u8.ToArray();
        Assert(!PubgSaveCodec.IsGvas(bareHeader), "A 4-byte GVAS header is not a valid save");
        Assert(!PubgSaveCodec.TryRead(bareHeader, out _, out var e4) && e4.Contains("truncated") && e4.Contains("GVAS"),
            "Header-only GVAS must be reported as truncated, not as a non-GVAS file: " + e4);
        var barePatch = PubgSaveCodec.Patch(bareHeader, 8, 8, 6, 6, true);
        Assert(!barePatch.Ok && barePatch.Error.Contains("truncated"), "Truncated save must be refused with a truncated error: " + barePatch.Error);
    });

    Check("PubgGraphicsTierCatalog maps labels, validates ranges and warns on heavy combos", () =>
    {
        Assert(PubgGraphicsTierCatalog.FindQuality("Ultra HDR")?.Value == 6, "Ultra HDR -> 6");
        Assert(PubgGraphicsTierCatalog.FindQuality("Ultra HD")?.Value == 6, "Ultra HD alias -> 6");
        Assert(PubgGraphicsTierCatalog.FindQuality("Extreme HDR")?.Value == 7, "Extreme HDR -> 7");
        Assert(PubgGraphicsTierCatalog.FindQuality("Auto") == null, "Auto is not a numeric tier");
        Assert(PubgGraphicsTierCatalog.FindFrame("120 FPS")?.Value == 8, "120 FPS alias -> 8");
        Assert(PubgGraphicsTierCatalog.FindFrame("Ultra Extreme")?.Value == 8, "Ultra Extreme -> 8");
        Assert(PubgGraphicsTierCatalog.FindFrame("90 FPS")?.Value == 6, "90 FPS alias -> 6");
        Assert(PubgGraphicsTierCatalog.FindFrame("Auto") == null, "Auto frame target must be rejected");
        Assert(!PubgGraphicsTierCatalog.IsInRange(0, 8) && !PubgGraphicsTierCatalog.IsInRange(8, 8) && !PubgGraphicsTierCatalog.IsInRange(7, 1) &&
               PubgGraphicsTierCatalog.IsInRange(1, 2) && PubgGraphicsTierCatalog.IsInRange(7, 8), "Range validation wrong");
        var heavy = PubgGraphicsTierCatalog.CompatibilityWarnings(6, 8, emulatorFpsCap: 60, emulatorVulkan: false);
        Assert(heavy.Count >= 3, "Expected Vulkan + device profile + cap + heavy warnings: " + string.Join(" | ", heavy));
        var light = PubgGraphicsTierCatalog.CompatibilityWarnings(2, 4, emulatorFpsCap: 60, emulatorVulkan: false);
        Assert(light.Count == 0, "Balanced combo should not warn: " + string.Join(" | ", light));
    });

    var baseKeymapPath = FindBundledBaseKeymap();
    var baseTemplate = GameLoopKeymapTransform.LoadTemplate(baseKeymapPath);

    Check("PerspectiveProfileCatalog exposes iPad/Normal/Competitive profiles with GameLoop aspect compatibility", () =>
    {
        Assert(PerspectiveProfileCatalog.Categories.SequenceEqual(new[] { PerspectiveCategory.Ipad, PerspectiveCategory.Normal, PerspectiveCategory.Competitive }),
            "Category order must be iPad, Normal, Competitive");
        var expected = new Dictionary<PerspectiveCategory, (int W, int H)[]>
        {
            [PerspectiveCategory.Ipad] = [(1440, 1080), (1600, 1200), (1920, 1440), (2048, 1536), (1720, 1440), (1920, 1200), (2560, 1600)],
            [PerspectiveCategory.Normal] = [(1280, 720), (1600, 900), (1920, 1080), (2340, 1080), (2400, 1080), (2560, 1440), (2560, 1080)],
            [PerspectiveCategory.Competitive] = [(1280, 960), (1440, 1080), (1600, 1200), (1720, 1080), (1720, 1440), (1920, 1080)]
        };
        foreach (var (category, dims) in expected)
        {
            var actual = PerspectiveProfileCatalog.InCategory(category).Select(p => (p.Width, p.Height)).ToList();
            Assert(actual.Count == dims.Length && actual.SequenceEqual(dims), $"{category} profiles mismatch: {string.Join(", ", actual)}");
        }
        Assert(PerspectiveProfileCatalog.All.Count == 20, $"Expected 20 fixed profiles, got {PerspectiveProfileCatalog.All.Count}");
        Assert(PerspectiveProfileCatalog.All.Select(p => p.Id).Distinct().Count() == 20, "Profile ids must be unique");
        Assert(PerspectiveProfileCatalog.All.All(p => !p.IsCustom && !string.IsNullOrWhiteSpace(p.Name) && !string.IsNullOrWhiteSpace(p.AspectLabel)), "Every fixed profile needs a name and aspect label");
        Assert(PerspectiveProfileCatalog.CategoryKey(PerspectiveCategory.Ipad) == "Input.CategoryIpad" &&
               PerspectiveProfileCatalog.CategoryKey(PerspectiveCategory.Normal) == "Input.CategoryNormal" &&
               PerspectiveProfileCatalog.CategoryKey(PerspectiveCategory.Competitive) == "Input.CategoryCompetitive", "Category keys wrong");

        var ipad43 = PerspectiveProfileCatalog.FindById("ipad-1440x1080")!;
        Assert(ipad43.AspectLabel == "4:3" && ipad43.GameLoopAspectId == "ipad-4-3" && ipad43.GameLoopAspectSupported, "1440x1080 must map to iPad 4:3");
        Assert(PerspectiveProfileCatalog.FindById("ipad-2560x1600")!.GameLoopAspectId == "tablet-16-10", "2560x1600 must map to 16:10 tablet");
        Assert(PerspectiveProfileCatalog.FindById("ipad-1920x1200")!.GameLoopAspectId == "tablet-16-10", "1920x1200 must map to 16:10");
        var iPad1720x1440 = PerspectiveProfileCatalog.FindById("ipad-1720x1440")!;
        Assert(!iPad1720x1440.GameLoopAspectSupported && iPad1720x1440.GameLoopAspectId == null, "1720x1440 has no GameLoop aspect preset");
        Assert(PerspectiveProfileCatalog.FindById("normal-1920x1080")!.GameLoopAspectId == "off", "1920x1080 must map to 16:9 off");
        Assert(PerspectiveProfileCatalog.FindById("normal-2560x1440")!.GameLoopAspectId == "off", "2560x1440 must map to 16:9 off");
        Assert(PerspectiveProfileCatalog.FindById("normal-2560x1080")!.GameLoopAspectId == "ultrawide-21-9", "2560x1080 must map to ultrawide 21:9");
        Assert(PerspectiveProfileCatalog.FindById("normal-2340x1080")!.GameLoopAspectId == null &&
               PerspectiveProfileCatalog.FindById("normal-2400x1080")!.GameLoopAspectId == null, "2340x1080 and 2400x1080 have no GameLoop aspect preset");
        var comp1720 = PerspectiveProfileCatalog.FindById("comp-1720x1080")!;
        Assert(comp1720.AspectLabel == "16:10" && comp1720.GameLoopAspectId == "tablet-16-10", "1720x1080 must resolve to 16:10");
        Assert(PerspectiveProfileCatalog.FindById("comp-1280x960")!.GameLoopAspectId == "ipad-4-3", "1280x960 must map to 4:3");

        Assert(PerspectiveProfileCatalog.ForSize(1920, 1080).Id == "normal-1920x1080", "ForSize must prefer Normal category");
        Assert(PerspectiveProfileCatalog.ForSize(1440, 1080).Id == "ipad-1440x1080", "ForSize must prefer iPad over Competitive");
        Assert(PerspectiveProfileCatalog.ForSize(1600, 900).Id == "normal-1600x900", "ForSize normal wrong");
        var unknown = PerspectiveProfileCatalog.ForSize(900, 700);
        Assert(unknown.IsCustom && unknown.Id == "custom" && PerspectiveProfileCatalog.StorageKey(unknown) == "custom-900x700", "Unknown size must be custom");
        var clamped = PerspectiveProfileCatalog.Custom(99999, 10);
        Assert(clamped.Width == 3840 && clamped.Height == 576 && PerspectiveProfileCatalog.StorageKey(clamped) == "custom-3840x576", "Custom clamping wrong");
        Assert(PerspectiveProfileCatalog.FindById("custom-1600x900")?.Dimensions == "1600×900", "FindById must resolve custom-WxH ids");
        Assert(GameLoopDisplayMapping.AspectIdForRatio(3.0 / 2.0) == "ipad-pro-11", "3:2 must map to iPad Pro 11");
    });

    Check("GL FINAL ready layouts keep all 59 buttons, stack intentional keys and adapt per aspect", () =>
    {
        var points = GameLoopKeymapTransform.ExtractPoints(baseTemplate.SolutionXml);
        Assert(points.Count == 59, $"Expected 59 GL FINAL bindings, got {points.Count}");
        Assert(points.Select(p => p.Index).SequenceEqual(Enumerable.Range(0, 59)), "Point indices must be sequential");
        Assert(points.All(p => !string.IsNullOrWhiteSpace(p.KeyLabel) && !string.IsNullOrWhiteSpace(p.ActionName)), "Every key needs a label and action");
        Assert(points.Any(p => p.KeyLabel == "LMB") && points.Any(p => p.KeyLabel == "RMB") && points.Any(p => p.KeyLabel == "WASD") &&
               points.Any(p => p.KeyLabel == "SPC") && points.Any(p => p.KeyLabel == "DRV"), "Expected mouse/keyboard labels missing from template");

        var p1080 = PerspectiveProfileCatalog.FindById("normal-1920x1080")!;
        var l1080 = PerspectiveKeymapCatalog.CreateReady(p1080, baseTemplate);
        Assert(l1080.Bindings.Count == 59 && l1080.ProfileId == "normal-1920x1080" && l1080.ResolutionWidth == 1920 && l1080.ResolutionHeight == 1080, "Ready layout metadata wrong");
        Assert(l1080.Name == "GL FINAL · 1920×1080" && l1080.Id == "ready-normal-1920x1080", "Ready layout name/id wrong");
        Assert(l1080.Bindings.Select(b => b.Id).SequenceEqual(Enumerable.Range(0, 59).Select(i => $"p{i}")), "Binding ids must be p0..p58");
        for (var i = 0; i < 59; i++)
        {
            Assert(Math.Abs(l1080.Bindings[i].XPercent - points[i].X * 100) < 0.011 &&
                   Math.Abs(l1080.Bindings[i].YPercent - points[i].Y * 100) < 0.011, $"16:9 layout must equal GL FINAL base at pin {i}");
        }
        Assert(l1080.Bindings.All(b => b.SizePercent is >= KeymapLayoutEngine.MinSizePercent and <= KeymapLayoutEngine.MaxSizePercent), "SizePercent out of range");
        KeymapLayoutEngine.ClampPins(l1080);
        Assert(l1080.Bindings.All(b => b.XPercent is >= 0.4 and <= 99.6 && b.YPercent is >= 0.4 and <= 99.6), "1080p ready layout coordinates out of range");
        var distinctPositions = l1080.Bindings.Select(b => $"{b.XPercent:F2}:{b.YPercent:F2}").Distinct().Count();
        Assert(distinctPositions < l1080.Bindings.Count, "Stacked GL FINAL keys must stay stacked");

        Assert(Math.Abs(GameLoopKeymapTransform.MapX(0, 4.0 / 3)) < 1e-9 && Math.Abs(GameLoopKeymapTransform.MapX(1, 4.0 / 3) - 1) < 1e-9, "Edges must stay anchored");
        Assert(Math.Abs(GameLoopKeymapTransform.MapX(0.5, 4.0 / 3) - 0.5) < 1e-9, "Center must stay fixed");
        Assert(Math.Abs(GameLoopKeymapTransform.MapX(0.37, 16.0 / 9) - 0.37) < 1e-12, "16:9 must be an identity transform");
        Assert(Math.Abs(GameLoopKeymapTransform.MapX(0.25, 4.0 / 3) - 0.25) < 1e-12 && Math.Abs(GameLoopKeymapTransform.MapX(0.75, 4.0 / 3) - 0.75) < 1e-12,
            "Narrow 4:3 must not squeeze X globally; calibration is per key");
        Assert(GameLoopKeymapTransform.MapX(0.25, 2560.0 / 1080.0) < 0.25 && GameLoopKeymapTransform.MapX(0.75, 2560.0 / 1080.0) > 0.75,
            "Ultrawide must spread interior keys outward");
        Assert(l1080.MappingVersion == GameLoopKeymapTransform.MappingVersion, "Ready layout must carry the current mapping version");
        Assert(Math.Abs(GameLoopKeymapTransform.AspectBlend(16.0 / 9.0)) < 1e-12 &&
               Math.Abs(GameLoopKeymapTransform.AspectBlend(4.0 / 3.0) - 1.0) < 1e-12 &&
               Math.Abs(GameLoopKeymapTransform.AspectBlend(16.0 / 10.0) - 0.4) < 1e-9,
            "Aspect blend must be 0 at 16:9, 1 at 4:3 and linear in between");

        // Calibrated 4:3 layout: only the keys whose HUD controls move on iPad are shifted;
        // every other key keeps its GL FINAL position (GL FINAL Y is kept for unlisted keys).
        var p43 = PerspectiveProfileCatalog.FindById("ipad-1440x1080")!;
        var l43 = PerspectiveKeymapCatalog.CreateReady(p43, baseTemplate);
        Assert(l43.MappingVersion == GameLoopKeymapTransform.MappingVersion, "4:3 ready layout must carry the current mapping version");
        var expectedShifts43 = new (int Index, double Dx, double Dy)[]
        {
            (35, 0.014041, -0.002220), (27, -0.008483, 0.098888), (19, -0.013451, 0.098888),
            (34, 0.034665, 0.000700), (29, -0.008990, 0.007753), (3, -0.033436, 0.009008),
            (23, -0.024617, 0.009934), (30, -0.006248, -0.000008), (25, -0.006248, -0.000008),
            (7, -0.022054, 0.037875), (6, -0.006459, -0.031912), (43, 0.009261, -0.036745),
            (44, 0.006786, -0.087632), (33, -0.017056, -0.132052), (31, 0.074030, 0.029167)
        };
        foreach (var (idx, dx, dy) in expectedShifts43)
        {
            var (mx, my) = GameLoopKeymapTransform.MapPoint(idx, points[idx].X, points[idx].Y, 4.0 / 3.0);
            Assert(Math.Abs(mx - (points[idx].X + dx)) < 1e-9 && Math.Abs(my - (points[idx].Y + dy)) < 1e-9,
                $"4:3 calibration shift mismatch at pin {idx}");
            Assert(Math.Abs(l43.Bindings[idx].XPercent - mx * 100) < 0.011 && Math.Abs(l43.Bindings[idx].YPercent - my * 100) < 0.011,
                $"4:3 ready layout must match MapPoint at pin {idx}");
        }
        var anchored43 = expectedShifts43.Select(s => s.Index).ToHashSet();
        for (var i = 0; i < 59; i++)
        {
            if (anchored43.Contains(i)) continue;
            var (mx, my) = GameLoopKeymapTransform.MapPoint(i, points[i].X, points[i].Y, 4.0 / 3.0);
            Assert(Math.Abs(mx - points[i].X) < 1e-12 && Math.Abs(my - points[i].Y) < 1e-12,
                $"Unanchored key {i} must keep its GL FINAL position at 4:3");
        }

        // Touch-centre spot checks against the live 1440×1080 GameLoop capture.
        void AssertLiveCenter(int idx, double offsetX, double offsetY, double liveX, double liveY)
        {
            var (mx, my) = GameLoopKeymapTransform.MapPoint(idx, points[idx].X, points[idx].Y, 4.0 / 3.0);
            Assert(Math.Abs(mx * 1440 + offsetX - liveX) <= 1.0 && Math.Abs(my * 1080 + offsetY - liveY) <= 1.0,
                $"4:3 key {idx} centre ({mx * 1440 + offsetX:F1},{my * 1080 + offsetY:F1}) must land on live icon ({liveX},{liveY})");
        }
        AssertLiveCenter(27, 13.7, 13, 146, 707);    // Q peek-left
        AssertLiveCenter(19, 13.7, 13, 225, 707);    // E peek-right
        AssertLiveCenter(35, 0, 0, 73, 550);         // fire button
        AssertLiveCenter(34, 0, 0, 256.5, 848);      // joystick
        AssertLiveCenter(29, 13.7, 13, 270, 993);    // view switch
        AssertLiveCenter(30, 13.7, 13, 1361, 1041);  // prone
        AssertLiveCenter(7, 28, 14, 1396, 896);      // jump (pill)
        AssertLiveCenter(6, 22, 14, 1278, 24);       // settings gear (pill)
        AssertLiveCenter(43, 13.7, 13, 1277, 80);    // speaker
        AssertLiveCenter(44, 13.7, 13, 1277, 116);   // mic
        AssertLiveCenter(33, 13.7, 13, 1235, 117.5); // sprint
        AssertLiveCenter(31, 20, 14, 1233, 80);      // emote (pill)

        Assert(l43.Bindings.Count == 59 && l43.Bindings.All(b => b.XPercent is >= 0.4 and <= 99.6 && b.YPercent is >= 0.4 and <= 99.6), "4:3 ready layout invalid");

        var signatures = new HashSet<string>();
        foreach (var profile in PerspectiveProfileCatalog.All)
        {
            var layout = PerspectiveKeymapCatalog.CreateReady(profile, baseTemplate);
            KeymapLayoutEngine.ClampPins(layout);
            Assert(layout.Bindings.Count == 59, $"{profile.Id}: expected 59 bindings");
            Assert(layout.Bindings.All(b => b.XPercent is >= 0.4 and <= 99.6 && b.YPercent is >= 0.4 and <= 99.6), $"{profile.Id}: pin coordinates out of range");
            Assert(layout.Bindings.All(b => b.SizePercent is >= KeymapLayoutEngine.MinSizePercent and <= KeymapLayoutEngine.MaxSizePercent), $"{profile.Id}: size out of range");
            signatures.Add(string.Join("|", layout.Bindings.Select(b => $"{b.XPercent:F2}:{b.YPercent:F2}")));
        }
        // Coordinates are canvas percentages, so 7 distinct aspect shapes cover the 20 fixed profiles
        // (1720×1440, 16:9 and ultrawide; 4:3 shapes share one calibrated layout).
        Assert(signatures.Count == 7, $"Expected 7 unique aspect shapes across 20 profiles, got {signatures.Count}");
        var sameShape = PerspectiveKeymapCatalog.CreateReady(PerspectiveProfileCatalog.FindById("comp-1920x1080")!, baseTemplate);
        Assert(sameShape.Bindings.Zip(l1080.Bindings, (a, b) => Math.Abs(a.XPercent - b.XPercent) < 1e-9 && Math.Abs(a.YPercent - b.YPercent) < 1e-9).All(x => x),
            "Profiles with the same aspect must share the same canvas shape distribution");
        var otherShape = PerspectiveKeymapCatalog.CreateReady(PerspectiveProfileCatalog.FindById("ipad-2560x1600")!, baseTemplate);
        Assert(otherShape.Bindings.Zip(l1080.Bindings, (a, b) => Math.Abs(a.XPercent - b.XPercent) > 0.01).Any(x => x),
            "Different aspects must produce different distributions");
    });

    Check("GameLoopKeymapTransform rewrites solution header, transforms normalized coords and leaves relative attributes untouched", () =>
    {
        static string AttrSeq(string xml, string attr) =>
            string.Join("|", System.Text.RegularExpressions.Regex.Matches(xml, $@"\b{attr}=""([^""]*)""").Select(m => m.Groups[1].Value));
        static List<string> NumTokens(string xml, string attr)
        {
            var list = new List<string>();
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(xml, $@"{attr}=""([^""]*)"""))
                foreach (System.Text.RegularExpressions.Match n in System.Text.RegularExpressions.Regex.Matches(m.Groups[1].Value, @"-?\d+(?:\.\d+)?"))
                    list.Add(n.Value);
            return list;
        }

        var p1080 = PerspectiveProfileCatalog.FindById("normal-1920x1080")!;
        var transformed169 = GameLoopKeymapTransform.TransformSolution(baseTemplate.SolutionXml, p1080, null, out var id169, out var name169);
        Assert(id169 == GameLoopKeymapTransform.SolutionIdFor(p1080) && name169 == "GL FINAL 1920x1080", "Solution id/name wrong");
        Assert(long.TryParse(id169, out _) && id169 != GameLoopKeymapTransform.BaseSolutionId, "Solution id must be numeric and distinct from base");
        Assert(id169 != GameLoopKeymapTransform.SolutionIdFor(PerspectiveProfileCatalog.FindById("comp-1920x1080")!), "Distinct profiles need distinct solution ids");
        Assert(transformed169.Contains($"SolutionName=\"{name169}\""), "Header SolutionName not rewritten");
        Assert(transformed169.Contains($"SolutionID=\"{{&quot;id&quot;:&quot;{id169}&quot;,&quot;type&quot;:0}}\""), "Header SolutionID not rewritten");

        var basePoints = GameLoopKeymapTransform.ExtractPoints(baseTemplate.SolutionXml);
        var outPoints = GameLoopKeymapTransform.ExtractPoints(transformed169);
        Assert(outPoints.Count == 59, "Transformed XML must keep 59 elements");
        for (var i = 0; i < 59; i++)
            Assert(Math.Abs(outPoints[i].X - basePoints[i].X) < 1e-5 && Math.Abs(outPoints[i].Y - basePoints[i].Y) < 1e-5,
                $"16:9 transform must be identity at point {i}");

        foreach (var attr in new[] { "Sensi_X", "Sensi_Y", "Center_X", "Center_Y", "WidthRatio", "HeightRatio", "MoveRadius", "MoveRange", "Cancel_X", "Cancel_Y", "Offset", "Click_Offset" })
            Assert(AttrSeq(baseTemplate.SolutionXml, attr) == AttrSeq(transformed169, attr), $"Relative attribute {attr} must stay untouched");
        foreach (var attr in new[] { "MacroInst", "KeyMouseSlidePoints" })
        {
            var b = NumTokens(baseTemplate.SolutionXml, attr);
            var t = NumTokens(transformed169, attr);
            Assert(b.Count > 0 && b.Count == t.Count, $"{attr} numeric token count changed");
            for (var i = 0; i < b.Count; i++)
                Assert(Math.Abs(double.Parse(b[i], System.Globalization.CultureInfo.InvariantCulture) - double.Parse(t[i], System.Globalization.CultureInfo.InvariantCulture)) < 1e-5,
                    $"{attr} token {i} changed at 16:9");
        }

        var p43 = PerspectiveProfileCatalog.FindById("ipad-1440x1080")!;
        var transformed43 = GameLoopKeymapTransform.TransformSolution(baseTemplate.SolutionXml, p43, null, out var id43, out _);
        var layout43 = PerspectiveKeymapCatalog.CreateReady(p43, baseTemplate);
        var points43 = GameLoopKeymapTransform.ExtractPoints(transformed43);
        for (var i = 0; i < 59; i++)
        {
            Assert(Math.Abs(points43[i].X * 100 - layout43.Bindings[i].XPercent) < 0.02 &&
                   Math.Abs(points43[i].Y * 100 - layout43.Bindings[i].YPercent) < 0.02,
                $"Transformed XML must match ready layout coords at pin {i}");
        }
        Assert(points43.Zip(basePoints, (a, b) => Math.Abs(a.X - b.X) > 0.001).Count() >= 10, "4:3 transform must move the calibrated key coordinates");
        // Nested switch points close to the anchor follow the calibrated shift (Tab/I Backpage),
        // far-away children and MacroInst media keys keep their GL FINAL values at 4:3.
        Assert(transformed43.Contains("Point_X=\"0.030278\" Point_Y=\"0.935185\""), "Tab/I Backpage nested point must follow the calibrated shift");
        Assert(!transformed43.Contains("Point_X=\"0.063714\" Point_Y=\"0.926177\""), "Base Backpage point must be rewritten for 4:3");
        Assert(transformed43.Contains("Point_X=\"0.044430\" Point_Y=\"0.752283\""), "Space brake nested point must stay at its base position");
        Assert(transformed43.Contains("Point_X=\"0.388726\" Point_Y=\"0.295573\""), "Far nested emote point must stay at its base position");
        Assert(AttrSeq(transformed43, "MacroInst") == AttrSeq(baseTemplate.SolutionXml, "MacroInst"), "Unanchored media MacroInst points must keep their base values at 4:3");
        var pWide = PerspectiveProfileCatalog.ForSize(2560, 1080);
        var transformedWide = GameLoopKeymapTransform.TransformSolution(baseTemplate.SolutionXml, pWide, null, out _, out _);
        Assert(AttrSeq(transformedWide, "MacroInst") != AttrSeq(baseTemplate.SolutionXml, "MacroInst"), "MacroInst normalized points must spread at ultrawide");
        Assert(AttrSeq(transformed43, "Sensi_X") == AttrSeq(baseTemplate.SolutionXml, "Sensi_X"), "Sensi_X must stay untouched for 4:3");
        Assert(id43 == GameLoopKeymapTransform.SolutionIdFor(p43) && id43 != id169, "4:3 solution id wrong");

        var custom43 = PerspectiveKeymapCatalog.CreateReady(p43, baseTemplate);
        var k = Array.FindIndex(custom43.Bindings.ToArray(), b => b.XPercent is > 20 and < 80);
        Assert(k >= 0, "No interior pin found");
        var pin = custom43.Bindings[k];
        var newX = pin.XPercent < 50 ? pin.XPercent + 3 : pin.XPercent - 3;
        var newY = pin.YPercent < 50 ? pin.YPercent + 2 : pin.YPercent - 2;
        pin.XPercent = newX;
        pin.YPercent = newY;
        var overrides = GameLoopKeymapTransform.ToOverrides(layout43, custom43);
        Assert(overrides.Count == 1 && overrides[0].Index == k, $"Expected one override for pin {k}, got {overrides.Count}");
        var transformedOverride = GameLoopKeymapTransform.TransformSolution(baseTemplate.SolutionXml, p43, overrides, out _, out _);
        var ovPoints = GameLoopKeymapTransform.ExtractPoints(transformedOverride);
        Assert(Math.Abs(ovPoints[k].X * 100 - newX) < 0.01 && Math.Abs(ovPoints[k].Y * 100 - newY) < 0.01,
            "Override did not move the selected pin element");
        Assert(Math.Abs(ovPoints[(k + 1) % 59].X * 100 - layout43.Bindings[(k + 1) % 59].XPercent) < 0.02, "Override must not move other pins");
    });

    Check("GameLoopKeymapProfileService applies every profile keymap and only supported aspects", () =>
    {
        foreach (var profile in PerspectiveProfileCatalog.All)
        {
            var db = CreateKeymapTestDb(Path.Combine(tempRoot, "profile-dbs", profile.Id + ".db"));
            var dataDir = Path.Combine(tempRoot, "profile-data", profile.Id);
            var svc = new GameLoopKeymapProfileService(db, dataDir, baseKeymapPath);
            var res = svc.Apply(profile);
            Assert(res.Success && res.GameLoopApplied, $"{profile.Id}: apply failed: {res.Message}");
            Assert(res.PinCount == 59 && res.SolutionId == GameLoopKeymapTransform.SolutionIdFor(profile), $"{profile.Id}: wrong pin count/solution id");
            Assert(res.AspectApplied == profile.GameLoopAspectSupported, $"{profile.Id}: AspectApplied mismatch ({res.AspectApplied})");
            if (profile.GameLoopAspectSupported)
                Assert(res.Message.Contains("verified", StringComparison.OrdinalIgnoreCase), $"{profile.Id}: supported aspect message should mention verification: {res.Message}");
            else
                Assert(res.Message.Contains("no GameLoop preset", StringComparison.OrdinalIgnoreCase), $"{profile.Id}: unsupported aspect note missing: {res.Message}");

            var dataKey = GameLoopKeymapTransform.KeymapDataKeyPrefix + res.SolutionId;
            var stored = ReadDbScalar(db, "SELECT value0 FROM key_map_configs_cache_official WHERE key = $k", ("$k", dataKey));
            var expected = GameLoopKeymapTransform.TransformSolution(baseTemplate.SolutionXml, profile, null, out _, out _);
            Assert(stored == expected, $"{profile.Id}: stored XML differs from expected transform");

            var modeJson = System.Text.Json.Nodes.JsonNode.Parse(ReadDbScalar(db,
                "SELECT value0 FROM key_map_configs_cache_official WHERE key = $k", ("$k", GameLoopKeymapTransform.ModeKey)))!.AsObject();
            Assert(modeJson["lastSolutionId"]!.GetValue<string>() == res.SolutionId &&
                   modeJson["lastSolutionIdType"]!["id"]!.GetValue<string>() == res.SolutionId, $"{profile.Id}: keymap_mode not switched");
            Assert(modeJson["solutions"]!.AsObject()[res.SolutionId]!["solutionName"]!.GetValue<string>() == res.SolutionName, $"{profile.Id}: solution name not stored");
            Assert(modeJson["solutions"]!.AsObject().ContainsKey(GameLoopKeymapTransform.BaseSolutionId), $"{profile.Id}: original solution entry was deleted");
            Assert(modeJson["modeId"]!.GetValue<int>() == 5, $"{profile.Id}: modeId changed");
            Assert(ReadDbScalar(db, "SELECT value0 FROM key_map_configs_cache_official WHERE key = $k", ("$k", GameLoopKeymapTransform.LastModeKey)) == "5", $"{profile.Id}: lastmodeid wrong");
            Assert(ReadDbScalar(db, "SELECT value0 FROM key_map_configs_cache_official WHERE key = $k",
                    ("$k", GameLoopKeymapTransform.KeymapDataKeyPrefix + GameLoopKeymapTransform.BaseSolutionId)) == "ORIGINAL_XML",
                $"{profile.Id}: original base keymap row must stay untouched");
            Assert(ReadDbScalar(db, "SELECT COUNT(*) FROM key_map_screenshot WHERE pkg_name = 'com.tencent.ig' AND mode_id = '5' AND solution_id = $s",
                    ("$s", res.SolutionId)) == "1", $"{profile.Id}: screenshot row missing");
            Assert(ReadDbScalar(db, "SELECT tips FROM key_map_aux_setting WHERE pkg_name = 'com.tencent.ig'") == "1", $"{profile.Id}: aux tips not enabled");
            Assert(File.Exists(db + ".nitrotac.bak"), $"{profile.Id}: db safety backup missing");
            Assert(svc.ReadAppliedProfileId() == profile.Id, $"{profile.Id}: applied profile record missing");
            Assert(File.Exists(Path.Combine(dataDir, "keymap_gameloop_original.json")), $"{profile.Id}: original keymap backup missing");

            var localJson = System.Text.Json.Nodes.JsonNode.Parse(ReadDbScalar(db,
                "SELECT value FROM configs WHERE key = 'androws.com.tencent.ig.local_user_config'"))!.AsObject();
            var (expAspect, expSelect) = profile.GameLoopAspectSupported ? GameLoopDisplayMapping.AspectFor(profile.GameLoopAspectId) : (5, false);
            Assert(localJson["aspect_ratio"]!.GetValue<int>() == expAspect && localJson["user_select_aspect_ratio"]!.GetValue<bool>() == expSelect,
                $"{profile.Id}: aspect mismatch: {localJson.ToJsonString()}");
            Assert(localJson["landscape_render_wnd_size"]![0]!.GetValue<int>() == 2560 && localJson["landscape_render_wnd_size"]![1]!.GetValue<int>() == 1440 &&
                   localJson["frame_rate"]!.GetValue<int>() == 120 && localJson["clarity"]!.GetValue<int>() == 2 &&
                   localJson["resolution"]![0]!.GetValue<int>() == 0 && localJson["resolution"]![1]!.GetValue<int>() == 0,
                $"{profile.Id}: profile apply must never touch resolution, clarity or frame rate: {localJson.ToJsonString()}");
            Assert(ReadDbScalar(db, "SELECT value FROM configs WHERE key = 'androws.com.tencent.ig.smk'") == "<root>ORIGINAL_KEYS</root>", $"{profile.Id}: unrelated config touched");
        }
    });

    Check("GameLoopKeymapProfileService keeps one original backup, honors custom edits and restores everything", () =>
    {
        var db = CreateKeymapTestDb(Path.Combine(tempRoot, "profile-restore.db"));
        var dataDir = Path.Combine(tempRoot, "profile-restore-data");
        var svc = new GameLoopKeymapProfileService(db, dataDir, baseKeymapPath);
        var profile = PerspectiveProfileCatalog.FindById("ipad-1440x1080")!;

        var res1 = svc.Apply(profile);
        Assert(res1.Success && res1.AspectApplied, "First apply failed: " + res1.Message);
        var backupPath = Path.Combine(dataDir, "keymap_gameloop_original.json");
        var backupText = File.ReadAllText(backupPath);
        Assert(backupText.Contains(GameLoopKeymapTransform.BaseSolutionId) && backupText.Contains("\"aspectRatio\":5"), "Original backup content wrong: " + backupText);

        var layout = PerspectiveKeymapCatalog.CreateReady(profile, baseTemplate);
        KeymapLayoutEngine.ClampPins(layout);
        var k = Array.FindIndex(layout.Bindings.ToArray(), b => b.XPercent is > 20 and < 80);
        var newX = layout.Bindings[k].XPercent < 50 ? layout.Bindings[k].XPercent + 4 : layout.Bindings[k].XPercent - 4;
        var newY = layout.Bindings[k].YPercent < 50 ? layout.Bindings[k].YPercent + 3 : layout.Bindings[k].YPercent - 3;
        layout.Bindings[k].XPercent = newX;
        layout.Bindings[k].YPercent = newY;
        var res2 = svc.Apply(profile, layout);
        Assert(res2.Success && res2.SolutionId == res1.SolutionId, "Second apply failed: " + res2.Message);
        Assert(File.ReadAllText(backupPath) == backupText, "Original backup must never be overwritten by later applies");
        var stored = ReadDbScalar(db, "SELECT value0 FROM key_map_configs_cache_official WHERE key = $k",
            ("$k", GameLoopKeymapTransform.KeymapDataKeyPrefix + res2.SolutionId));
        var pts = GameLoopKeymapTransform.ExtractPoints(stored);
        Assert(Math.Abs(pts[k].X * 100 - newX) < 0.02 && Math.Abs(pts[k].Y * 100 - newY) < 0.02, "Custom edit was not written into Configs.db");

        var restore = svc.RestoreOriginal();
        Assert(restore.Success, "Restore failed: " + restore.Message);
        var modeJson = System.Text.Json.Nodes.JsonNode.Parse(ReadDbScalar(db,
            "SELECT value0 FROM key_map_configs_cache_official WHERE key = $k", ("$k", GameLoopKeymapTransform.ModeKey)))!.AsObject();
        Assert(modeJson["lastSolutionId"]!.GetValue<string>() == GameLoopKeymapTransform.BaseSolutionId, "Restore must return active keymap to GL FINAL base");
        Assert(modeJson["solutions"]!.AsObject().Count == 1 && modeJson["solutions"]!.AsObject().ContainsKey(GameLoopKeymapTransform.BaseSolutionId),
            "Restore must return the original solutions map");
        Assert(ReadDbScalar(db, "SELECT value0 FROM key_map_configs_cache_official WHERE key = $k", ("$k", GameLoopKeymapTransform.LastModeKey)) == "5", "Restore must keep mode 5");
        var localJson = System.Text.Json.Nodes.JsonNode.Parse(ReadDbScalar(db,
            "SELECT value FROM configs WHERE key = 'androws.com.tencent.ig.local_user_config'"))!.AsObject();
        Assert(localJson["aspect_ratio"]!.GetValue<int>() == 5 && !localJson["user_select_aspect_ratio"]!.GetValue<bool>(), "Restore must bring back original aspect");
        Assert(localJson["landscape_render_wnd_size"]![0]!.GetValue<int>() == 2560 && localJson["landscape_render_wnd_size"]![1]!.GetValue<int>() == 1440 &&
               localJson["frame_rate"]!.GetValue<int>() == 120 && localJson["clarity"]!.GetValue<int>() == 2, "Restore must not touch resolution/clarity/frame rate");
        Assert(File.Exists(backupPath), "Restore must keep the backup file");
        Assert(!File.Exists(Path.Combine(dataDir, "keymap_applied_profile.json")) && svc.ReadAppliedProfileId() == null, "Applied profile record must be cleared after restore");
        Assert(svc.RestoreOriginal().Success, "Restore from the kept backup should remain repeatable");
    });

    Check("GameLoopKeymapTransform.IsStoredEquivalent tolerates GameLoop trigger rewrite but rejects real changes", () =>
    {
        var profile = PerspectiveProfileCatalog.FindById("ipad-1440x1080")!;
        var expected = GameLoopKeymapTransform.TransformSolution(baseTemplate.SolutionXml, profile, null, out _, out _);
        var anchor = expected.IndexOf(" Offset=\"2000\"", StringComparison.Ordinal);
        Assert(anchor > 0, "Fixture assumption: bundled template must contain Offset=\"2000\"");
        var gt = expected.IndexOf('>', anchor);
        var slash = gt > 0 && expected[gt - 1] == '/' ? gt - 1 : gt;
        var injected = expected[..slash] + " RawInputOffset=\"0.000000\"" + expected[slash..];
        Assert(injected != expected && injected.Contains(" RawInputOffset=\"0.000000\""), "Trigger simulation did not alter XML");
        Assert(GameLoopKeymapTransform.IsStoredEquivalent(injected, expected), "Trigger-injected attribute must still verify");
        Assert(GameLoopKeymapTransform.IsStoredEquivalent(expected, injected), "Equivalence must be symmetric");

        var m = System.Text.RegularExpressions.Regex.Match(injected, "Point_X=\"([^\"]*)\"");
        Assert(m.Success, "Expected a Point_X attribute");
        var v = double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        var movedValue = (v + 0.01).ToString("0.000000", System.Globalization.CultureInfo.InvariantCulture);
        var moved = injected[..m.Groups[1].Index] + movedValue + injected[(m.Groups[1].Index + m.Groups[1].Length)..];
        Assert(!GameLoopKeymapTransform.IsStoredEquivalent(moved, expected), "A moved pin must fail verification");
        Assert(!GameLoopKeymapTransform.IsStoredEquivalent("", expected) && !GameLoopKeymapTransform.IsStoredEquivalent("ORIGINAL_XML", expected),
            "Empty/unrelated XML must fail verification");
        Assert(!GameLoopKeymapTransform.IsStoredEquivalent(expected, expected.Replace("SolutionName=\"", "SolutionName=\"X")),
            "A different solution header must fail verification");
    });

    Check("Keymap services verify stored XML even when GameLoop glsuite trigger injects RawInputOffset", () =>
    {
        var db = CreateKeymapTestDb(Path.Combine(tempRoot, "profile-trigger.db"));
        using (var conn = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={db}"))
        {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
CREATE TRIGGER glsuite_keep_camera_offset AFTER INSERT ON key_map_configs_cache_official
WHEN substr(NEW.key, 1, 12) = 'keymap_data.' AND instr(NEW.value0, ' Offset=""2000""') > 0 AND instr(NEW.value0, ' RawInputOffset=') = 0 AND instr(substr(NEW.value0, instr(NEW.value0, ' Offset=""2000""')), '>') > 0
BEGIN
  UPDATE key_map_configs_cache_official
  SET value0 = (SELECT substr(v, 1, k - 1) || ' RawInputOffset=""0.000000""' || substr(v, k)
    FROM (SELECT v, g - (substr(v, g - 1, 1) = '/') AS k FROM (SELECT NEW.value0 AS v, instr(NEW.value0, ' Offset=""2000""') + instr(substr(NEW.value0, instr(NEW.value0, ' Offset=""2000""')), '>') - 1 AS g)))
  WHERE rowid = NEW.rowid;
END;";
            cmd.ExecuteNonQuery();
        }

        var dataDir = Path.Combine(tempRoot, "profile-trigger-data");
        var svc = new GameLoopKeymapProfileService(db, dataDir, baseKeymapPath);
        var profile = PerspectiveProfileCatalog.FindById("ipad-1440x1080")!;
        var res = svc.Apply(profile);
        Assert(res.Success && res.GameLoopApplied, "Profile apply must verify despite trigger rewrite: " + res.Message);
        var dataKey = GameLoopKeymapTransform.KeymapDataKeyPrefix + res.SolutionId;
        var stored = ReadDbScalar(db, "SELECT value0 FROM key_map_configs_cache_official WHERE key = $k", ("$k", dataKey));
        Assert(stored.Contains(" RawInputOffset=\"0.000000\"", StringComparison.Ordinal), "Test trigger did not fire; fixture invalid");
        var expected = GameLoopKeymapTransform.TransformSolution(baseTemplate.SolutionXml, profile, null, out _, out _);
        Assert(GameLoopKeymapTransform.IsStoredEquivalent(stored, expected), "Stored XML must remain equivalent after trigger rewrite");
        Assert(svc.ReadAppliedProfileId() == profile.Id, "Applied profile record must be written after verification");

        var ready = Path.Combine(tempRoot, "ready-trigger.xml");
        File.WriteAllText(ready,
            "<KeyMapFileData><Screenshot><RawData>AQIDBA==</RawData></Screenshot>" +
            "<KeyMapSolution SolutionID=\"555111\" SolutionName=\"Trigger Layout\"><Key Offset=\"2000\"/></KeyMapSolution></KeyMapFileData>");
        var imported = GameLoopKeymapImportService.ImportReadyKeymap(ready, db);
        Assert(imported.Success, "Ready keymap import must verify despite trigger rewrite: " + imported.Message);
        var importedStored = ReadDbScalar(db, "SELECT value0 FROM key_map_configs_cache_official WHERE key = $k",
            ("$k", "keymap_data.unlogin.com.tencent.ig.5.555111"));
        Assert(importedStored.Contains(" RawInputOffset=\"0.000000\"", StringComparison.Ordinal), "Test trigger did not fire for import; fixture invalid");
    });

    Check("GameLoopKeymapProfileService reports missing Configs.db without claiming success", () =>
    {
        var dataDir = Path.Combine(tempRoot, "missing-db-data");
        var svc = new GameLoopKeymapProfileService(Path.Combine(tempRoot, "does-not-exist.db"), dataDir, baseKeymapPath);
        var p = PerspectiveProfileCatalog.ForSize(1440, 1080);
        var res = svc.Apply(p);
        Assert(!res.Success && !res.GameLoopApplied && !res.AspectApplied, "Missing DB must not report success");
        Assert(res.PinCount == 59 && res.Message.Contains("not found", StringComparison.OrdinalIgnoreCase), "Missing DB message wrong: " + res.Message);
        Assert(svc.ReadAppliedProfileId() == null && !File.Exists(Path.Combine(dataDir, "keymap_gameloop_original.json")), "Missing DB must not write applied record/backup");
        Assert(!svc.RestoreOriginal().Success, "Restore without backup must fail");
    });

    Check("MouseAndKeymapService keeps independent per-profile layouts, backup and revert", () =>
    {
        var svc = new MouseAndKeymapService(new JsonStore(Path.Combine(tempRoot, "profile-keymaps")), baseKeymapPath);
        var activeBefore = svc.LoadActiveKeymap();
        var p1080 = PerspectiveProfileCatalog.FindById("normal-1920x1080")!;
        var pComp1080 = PerspectiveProfileCatalog.FindById("comp-1920x1080")!;
        var p2k = PerspectiveProfileCatalog.FindById("normal-2560x1440")!;

        var l1 = svc.LoadProfileKeymap(p1080);
        Assert(l1.Bindings.Count == 59 && l1.ProfileId == "normal-1920x1080" && l1.ResolutionWidth == 1920 && l1.ResolutionHeight == 1080, "Seed profile layout wrong");
        l1.Bindings[0].XPercent = 50;
        l1.Bindings[0].YPercent = 50;
        svc.SaveProfileKeymap(p1080, l1);

        var l2 = svc.LoadProfileKeymap(p2k);
        Assert(l2.Bindings.Count == 59 && l2.ResolutionWidth == 2560 && l2.ResolutionHeight == 1440, "Profile layout dimensions wrong");
        Assert(Math.Abs(l2.Bindings[0].XPercent - 50) > 0.5 || Math.Abs(l2.Bindings[0].YPercent - 50) > 0.5, "Saving one profile must not change another profile layout");

        var compLayout = svc.LoadProfileKeymap(pComp1080);
        Assert(Math.Abs(compLayout.Bindings[0].XPercent - 50) > 0.5 || Math.Abs(compLayout.Bindings[0].YPercent - 50) > 0.5, "Same-size profile in another category must keep its own saved layout");

        var l1Loaded = svc.LoadProfileKeymap(p1080);
        Assert(Math.Abs(l1Loaded.Bindings[0].XPercent - 50) < 0.01 && Math.Abs(l1Loaded.Bindings[0].YPercent - 50) < 0.01, "Profile layout did not round-trip");

        svc.ApplyProfileKeymap(l1Loaded);
        Assert(svc.HasOriginalActiveBackup(), "Applying a profile must back up the original active layout");
        var activeNow = svc.LoadActiveKeymap();
        Assert(activeNow.ResolutionWidth == 1920 && Math.Abs(activeNow.Bindings[0].XPercent - 50) < 0.01, "Applied profile is not active");

        l2.Bindings[0].XPercent = 35;
        l2.Bindings[0].YPercent = 35;
        svc.SaveProfileKeymap(p2k, l2);
        svc.ApplyProfileKeymap(l2);
        Assert(svc.LoadActiveKeymap().ResolutionWidth == 2560, "Second apply did not switch active layout");
        Assert(svc.RestoreOriginalActiveKeymap(), "Restore original active layout failed");
        var restored = svc.LoadActiveKeymap();
        Assert(restored.ResolutionWidth == activeBefore.ResolutionWidth && restored.Bindings.Count == activeBefore.Bindings.Count, "Original active layout was not restored intact");

        var reverted = svc.RevertProfileKeymap(p1080);
        var fresh = PerspectiveKeymapCatalog.CreateReady(p1080, baseTemplate);
        Assert(reverted.Bindings.Count == 59 && Math.Abs(reverted.Bindings[0].XPercent - fresh.Bindings[0].XPercent) < 0.01, "Revert must regenerate the ready GL FINAL distribution");
        Assert(reverted.Bindings.Select(b => $"{b.XPercent:F2}:{b.YPercent:F2}").Distinct().Count() < reverted.Bindings.Count, "Revert must keep intentional stacked keys");
        Assert(Math.Abs(svc.LoadProfileKeymap(pComp1080).Bindings[0].XPercent - compLayout.Bindings[0].XPercent) < 0.01, "Reverting one profile must not touch another");
    });

    Check("MouseAndKeymapService rebases legacy MappingVersion 0 profile layouts onto the calibrated mapping", () =>
    {
        var dir = Path.Combine(tempRoot, "legacy-profile-keymaps");
        var store = new JsonStore(dir);
        var profile = PerspectiveProfileCatalog.FindById("ipad-1440x1080")!;
        var key = PerspectiveProfileCatalog.StorageKey(profile);
        var file = $"keymap_profile_{key}.json";
        var fresh = PerspectiveKeymapCatalog.CreateReady(profile, baseTemplate);

        // Untouched legacy layout: generated by the old horizontal squeeze, no MappingVersion.
        var legacy = PerspectiveKeymapCatalog.CreateReadyLegacy(profile, baseTemplate);
        legacy.MappingVersion = 0;
        var legacyQx = legacy.Bindings[27].XPercent;
        Assert(Math.Abs(legacyQx - fresh.Bindings[27].XPercent) > 1.0, "Legacy and calibrated Q pin must really differ (test sanity)");
        store.Save(file, legacy);

        var svc = new MouseAndKeymapService(store, baseKeymapPath);
        var loaded = svc.LoadProfileKeymap(profile);
        Assert(loaded.MappingVersion == GameLoopKeymapTransform.MappingVersion, "Migrated layout must carry the current mapping version");
        for (var i = 0; i < fresh.Bindings.Count; i++)
            Assert(Math.Abs(loaded.Bindings[i].XPercent - fresh.Bindings[i].XPercent) < 0.011 &&
                   Math.Abs(loaded.Bindings[i].YPercent - fresh.Bindings[i].YPercent) < 0.011,
                $"Untouched legacy pin {i} must rebase exactly onto the calibrated default");
        Assert(GameLoopKeymapTransform.ToOverrides(fresh, loaded).Count == 0, "Untouched migrated layout must equal the calibrated default (no overrides)");
        var persisted = File.ReadAllText(store.GetPath(file));
        Assert(persisted.Contains("\"mappingVersion\": 2"), "Migration must be persisted to disk");

        // Customised legacy layout: the user's own pin delta must survive the rebase.
        var customDir = Path.Combine(tempRoot, "legacy-custom-keymaps");
        var customStore = new JsonStore(customDir);
        var customLegacy = PerspectiveKeymapCatalog.CreateReadyLegacy(profile, baseTemplate);
        customLegacy.MappingVersion = 0;
        var customQx = customLegacy.Bindings[27].XPercent + 2.5;
        var customQy = customLegacy.Bindings[27].YPercent - 1.5;
        customLegacy.Bindings[27].XPercent = customQx;
        customLegacy.Bindings[27].YPercent = customQy;
        customStore.Save(file, customLegacy);

        var customLoaded = new MouseAndKeymapService(customStore, baseKeymapPath).LoadProfileKeymap(profile);
        Assert(customLoaded.MappingVersion == GameLoopKeymapTransform.MappingVersion, "Custom legacy layout must be migrated too");
        Assert(Math.Abs(customLoaded.Bindings[27].XPercent - (fresh.Bindings[27].XPercent + 2.5)) < 0.011 &&
               Math.Abs(customLoaded.Bindings[27].YPercent - (fresh.Bindings[27].YPercent - 1.5)) < 0.011,
            $"User delta must be preserved on Q pin: got ({customLoaded.Bindings[27].XPercent},{customLoaded.Bindings[27].YPercent})");
        var customOv = GameLoopKeymapTransform.ToOverrides(fresh, customLoaded);
        Assert(customOv.Count == 1 && customOv[0].Index == 27, $"Expected only the Q override to survive, got {customOv.Count}");
        Assert(Math.Abs(customLoaded.Bindings[26].XPercent - fresh.Bindings[26].XPercent) < 0.011, "Other legacy pins must rebase to the calibrated default");
    });

    Check("PubgSaveCodec switches HDR+120 to Smooth+120 with no leftover quality and supports separate fields", () =>
    {
        var hdr = BuildSave(8, 8, 5, 5, 1);
        var patch = PubgSaveCodec.Patch(hdr, 8, 8, 2, 2, true);
        Assert(patch.Ok, "Patch failed: " + patch.Error);
        Assert(PubgSaveCodec.TryRead(patch.Data, out var v, out _), "Read failed");
        Assert(v!.BattleQuality == 2 && v.LobbyQuality == 2 && v.BattleFps == 8 && v.LobbyFps == 8 && !v.AutoAdapts,
            "Old HDR tier lingered after switch: " + v);
        Assert(patch.Data.Where((b, i) => b != hdr[i]).Count() == 3, "Expected only 2 quality bytes + auto-adapt byte to differ");

        var qualityOnly = PubgSaveCodec.Patch(hdr, null, null, 2, 2, false);
        Assert(qualityOnly.Ok && PubgSaveCodec.TryRead(qualityOnly.Data, out var qv, out _) &&
               qv!.BattleFps == 8 && qv.LobbyFps == 8 && qv.BattleQuality == 2 && qv.LobbyQuality == 2,
            "Quality-only patch must not touch frame rate");

        var frameOnly = PubgSaveCodec.Patch(hdr, 4, 4, null, null, false);
        Assert(frameOnly.Ok && PubgSaveCodec.TryRead(frameOnly.Data, out var fv, out _) &&
               fv!.BattleQuality == 5 && fv.LobbyQuality == 5 && fv.BattleFps == 4 && fv.LobbyFps == 4,
            "Frame-only patch must not touch quality");

        var mixed = PubgSaveCodec.Patch(hdr, 4, 8, 2, 5, false);
        Assert(mixed.Ok && PubgSaveCodec.TryRead(mixed.Data, out var mv, out _) &&
               mv!.LobbyFps == 4 && mv.BattleFps == 8 && mv.LobbyQuality == 2 && mv.BattleQuality == 5,
            "Match/Lobby values must be independent");

        var back = PubgSaveCodec.Patch(patch.Data, 8, 8, 5, 5, false);
        Assert(back.Ok && PubgSaveCodec.TryRead(back.Data, out var bv, out _) &&
               bv!.BattleQuality == 5 && bv.LobbyQuality == 5 && bv.BattleFps == 8 && bv.LobbyFps == 8,
            "Switching back to HDR+120 failed");
    });

    Check("All graphics × frame transitions apply cleanly and menu labels map uniquely", () =>
    {
        Assert(PubgGraphicsTierCatalog.Qualities.Count == 7 && PubgGraphicsTierCatalog.FrameRates.Count == 7, "Expected 7 quality and 7 frame tiers");
        Assert(PubgGraphicsTierCatalog.Qualities.Select(q => q.Value).Distinct().Count() == 7 &&
               PubgGraphicsTierCatalog.FrameRates.Select(f => f.Value).Distinct().Count() == 7, "Tier values must be unique");
        Assert(PubgGraphicsTierCatalog.Qualities.Select(q => q.Label).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 7 &&
               PubgGraphicsTierCatalog.FrameRates.Select(f => f.Label).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 7, "Menu labels must be unique");

        foreach (var q in PubgGraphicsTierCatalog.Qualities)
        {
            Assert(PubgGraphicsTierCatalog.FindQuality(q.Label)?.Value == q.Value, $"Menu quality label failed: {q.Label}");
            var canonical = PubgGraphicsTierCatalog.CanonicalQualityTarget(q.Value);
            Assert(PubgGraphicsTierCatalog.FindQuality(canonical)?.Value == q.Value, $"Canonical quality round-trip failed: {canonical}");
            Assert(DisplayProfile.NormalizeInGameTarget(canonical) == canonical, $"Quality target not canonical: {canonical}");
        }
        foreach (var f in PubgGraphicsTierCatalog.FrameRates)
        {
            Assert(PubgGraphicsTierCatalog.FindFrame(f.Label)?.Value == f.Value, $"Menu frame label failed: {f.Label}");
            var canonical = PubgGraphicsTierCatalog.CanonicalFrameTarget(f.Value);
            Assert(PubgGraphicsTierCatalog.FindFrame(canonical)?.Value == f.Value, $"Canonical frame round-trip failed: {canonical}");
            Assert(DisplayProfile.NormalizeInGameFrameRateTarget(canonical) == canonical, $"Frame target not canonical: {canonical}");
        }

        foreach (var q in PubgGraphicsTierCatalog.Qualities)
        {
            foreach (var f in PubgGraphicsTierCatalog.FrameRates)
            {
                var start = BuildSave(4, 4, 5, 5, 0);
                var patch = PubgSaveCodec.Patch(start, f.Value, f.Value, q.Value, q.Value, true);
                Assert(patch.Ok, $"{q.Value}/{f.Value} patch failed: {patch.Error}");
                Assert(patch.Data.Length == start.Length, $"{q.Value}/{f.Value} changed file length");
                Assert(PubgSaveCodec.TryRead(patch.Data, out var v, out _), $"{q.Value}/{f.Value} read-back failed");
                Assert(v!.BattleQuality == q.Value && v.LobbyQuality == q.Value && v.BattleFps == f.Value && v.LobbyFps == f.Value && !v.AutoAdapts,
                    $"{q.Value}/{f.Value} left stale values: {v}");
                Assert(PubgGraphicsTierCatalog.CompatibilityWarnings(q.Value, f.Value, 120, true) != null, "Warnings must be computable");
            }
        }
    });

    Check("Resolution and graphics quality are independent; quick presets never change engine settings", () =>
    {
        var p = PresetCatalog.DisplayPresets.First(x => x.Id == "crisp-2k-120").Clone();
        p.RenderApi = RenderApi.Vulkan;
        p.Dpi = 320;
        p.AntiAliasing = 4;
        var w = p.Width;
        var h = p.Height;

        p.SetGraphicsTier("Smooth");
        Assert(p.Width == w && p.Height == h, "Changing graphics tier must not change resolution");
        Assert(p.Quality == GraphicsQuality.Smooth && p.InGameGraphicsTarget == "Smooth" && p.InGameLobbyGraphicsTarget == "Smooth", "Smooth tier not applied to match+lobby");

        p.SetGraphicsTier("HDR");
        Assert(p.Width == w && p.Height == h && p.Quality == GraphicsQuality.HD && p.InGameGraphicsTarget == "HDR" && p.InGameLobbyGraphicsTarget == "HDR",
            "HDR tier must keep resolution and map emulator profile to HD");

        p.SetFrameTier("Ultra Extreme");
        Assert(p.Width == w && p.Height == h && p.InGameFrameRateTarget == "Ultra Extreme" && p.InGameLobbyFrameRateTarget == "Ultra Extreme",
            "Frame tier must not change resolution or quality");

        p.SetGraphicsTier("Smooth");
        Assert(p.InGameGraphicsTarget == "Smooth" && p.InGameLobbyGraphicsTarget == "Smooth" &&
               p.InGameFrameRateTarget == "Ultra Extreme" && p.InGameLobbyFrameRateTarget == "Ultra Extreme",
            "HDR+120 -> Smooth+120 must keep 120 and remove HDR in both match and lobby");

        var preset = PresetCatalog.QuickDisplayPresets.First(x => x.Id == "quick-competitive");
        p.ApplyQuickPreset(preset);
        Assert(p.Width == 1920 && p.Height == 1080 && p.InGameGraphicsTarget == "Smooth" && p.InGameLobbyGraphicsTarget == "Smooth" &&
               p.InGameFrameRateTarget == "Ultra Extreme" && p.MatchFps == 120, "Quick preset values wrong");
        Assert(p.RenderApi == RenderApi.Vulkan && p.Dpi == 320 && p.AntiAliasing == 4, "Quick preset must never change engine settings");
        Assert(PresetCatalog.QuickDisplayPresets.Select(x => x.Id).Distinct().Count() == PresetCatalog.QuickDisplayPresets.Count, "Quick preset ids must be unique");

        var mixed = new DisplayProfile
        {
            InGameGraphicsTarget = "HDR", InGameLobbyGraphicsTarget = "Smooth",
            InGameFrameRateTarget = "Ultra Extreme", InGameLobbyFrameRateTarget = "High"
        };
        mixed.Normalize();
        Assert(mixed.InGameGraphicsTarget == "HDR" && mixed.InGameLobbyGraphicsTarget == "Smooth" &&
               mixed.InGameFrameRateTarget == "Ultra Extreme" && mixed.InGameLobbyFrameRateTarget == "High", "Separate lobby targets lost in Normalize");
        Assert(mixed.EffectiveLobbyGraphicsTarget == "Smooth" && mixed.EffectiveLobbyFrameRateTarget == "High", "Effective lobby targets wrong");

        var fallback = new DisplayProfile { InGameGraphicsTarget = "HDR", InGameFrameRateTarget = "Ultra Extreme" };
        fallback.Normalize();
        Assert(fallback.EffectiveLobbyGraphicsTarget == "HDR" && fallback.EffectiveLobbyFrameRateTarget == "Ultra Extreme",
            "Lobby Auto must fall back to Match target");
        var cloned = mixed.Clone();
        Assert(cloned.InGameLobbyGraphicsTarget == "Smooth" && cloned.InGameLobbyFrameRateTarget == "High", "Clone must copy lobby targets");
    });

    Check("PubgInGameApplyRequest keeps separate lobby targets optional", () =>
    {
        var plain = new PubgInGameApplyRequest(6, 8);
        Assert(plain.LobbyQuality == null && plain.LobbyFrameRate == null, "Lobby targets must default to null");
        var separate = new PubgInGameApplyRequest(5, 8) { LobbyQuality = 2, LobbyFrameRate = 4 };
        Assert(separate.Quality == 5 && separate.FrameRate == 8 && separate.LobbyQuality == 2 && separate.LobbyFrameRate == 4, "Lobby init properties wrong");
        Assert(separate.ClearAutoAdapt && separate.LaunchAfter && separate.WaitForGameAfterLaunch, "Default flags changed");
    });

    Check("GameLoopResolutionCatalog exposes real PUBG options and 2K compatibility", () =>
    {
        Assert(GameLoopResolutionCatalog.Options.Count == 3, "Only SD 720P / HD 1080P / Ultra HD 2K should be exposed");
        Assert(GameLoopResolutionCatalog.Options.All(o => o.Label != "SD 720P" || o.PubgResolution == 0), "720P mapping wrong");
        Assert(GameLoopResolutionCatalog.FindByResolution(0).Width == 1280 && GameLoopResolutionCatalog.FindByResolution(0).Height == 720, "720P size wrong");
        Assert(GameLoopResolutionCatalog.FindByResolution(1).Width == 1920 && GameLoopResolutionCatalog.FindByResolution(1).Height == 1080, "1080P size wrong");
        Assert(GameLoopResolutionCatalog.FindByResolution(2).Width == 2560 && GameLoopResolutionCatalog.FindByResolution(2).Height == 1440, "2K size wrong");
        Assert(GameLoopResolutionCatalog.FindBySize(1920, 1080).PubgResolution == 1, "1080P by size wrong");
        Assert(GameLoopResolutionCatalog.FindBySize(1440, 1080).PubgResolution == 1, "1440x1080 must map to HD 1080P, not 720P");
        Assert(GameLoopResolutionCatalog.FindBySize(1600, 900).PubgResolution == 1, "1600x900 must map to HD 1080P");
        Assert(GameLoopResolutionCatalog.FindBySize(2560, 1920).PubgResolution == 2, "2560x1920 must map to Ultra HD 2K");
        Assert(GameLoopResolutionCatalog.FindBySize(1280, 960).PubgResolution == 0, "1280x960 stays SD 720P");
        Assert(GameLoopResolutionCatalog.FindForProfile(new DisplayProfile { Width = 1920, Height = 1080, ClarityGear = 1 }).PubgResolution == 2,
            "4K gear must select Ultra HD 2K");
        Assert(GameLoopResolutionCatalog.FindForProfile(new DisplayProfile { Width = 1920, Height = 1080, ClarityGear = 2 }).PubgResolution == 2,
            "2K gear must select Ultra HD 2K");
        Assert(GameLoopResolutionCatalog.FindForProfile(new DisplayProfile { Width = 2560, Height = 1440 }).PubgResolution == 2,
            "2560x1440 base resolution must select Ultra HD 2K");

        var hd = GameLoopResolutionCatalog.FindByResolution(1);
        var twoK = GameLoopResolutionCatalog.FindByResolution(2);
        Assert(GameLoopResolutionCatalog.CheckCompatibility(hd, RenderApi.OpenGLPlus, "Intel HD Graphics").Supported, "1080P must never be blocked");

        var blocked = GameLoopResolutionCatalog.CheckCompatibility(twoK, RenderApi.Vulkan, "NVIDIA GeForce GTX 1050 Ti");
        Assert(!blocked.Supported && blocked.Reason.Contains("GTX 1060"), "GTX 1050 must block 2K with GTX 1060 reason");
        var intelBlocked = GameLoopResolutionCatalog.CheckCompatibility(twoK, RenderApi.Vulkan, "Intel(R) UHD Graphics 630");
        Assert(!intelBlocked.Supported, "Intel iGPU must block 2K");

        var ok = GameLoopResolutionCatalog.CheckCompatibility(twoK, RenderApi.Vulkan, "NVIDIA GeForce RTX 3060");
        Assert(ok.Supported && ok.UsesVulkan && ok.Reason.Contains("Compatible", StringComparison.OrdinalIgnoreCase), "RTX + Vulkan should be 2K compatible");
        var gl = GameLoopResolutionCatalog.CheckCompatibility(twoK, RenderApi.OpenGLPlus, "NVIDIA GeForce RTX 3060");
        Assert(gl.Supported && !gl.UsesVulkan && gl.Reason.Contains("Vulkan"), "2K without Vulkan must show Vulkan hint");

        // Radeon RX cards must NOT be mistaken for old Radeon R5/R7/R9 series.
        var rx = GameLoopResolutionCatalog.CheckCompatibility(twoK, RenderApi.Vulkan, "AMD Radeon RX 580 Series");
        Assert(rx.Supported, "Radeon RX 580 must not be blocked by the old Radeon R series check");
        var r7 = GameLoopResolutionCatalog.CheckCompatibility(twoK, RenderApi.Vulkan, "AMD Radeon R7 240");
        Assert(!r7.Supported, "Old Radeon R7 240 should still be blocked");

        // Desktop note: 2K/4K larger than the Windows desktop is still written explicitly and rendered
        // via the virtual display; only the visible window is bounded by the desktop.
        var profile2K = new DisplayProfile { Width = 2560, Height = 1440 };
        var note1080 = GameLoopResolutionCatalog.DesktopWindowNote(profile2K, 16.0 / 9.0, 1920, 1080);
        Assert(note1080 != null && note1080.Contains("Desktop note") && note1080.Contains("virtual display") &&
               note1080.Contains("2560×1440") && note1080.Contains("Ultra HD 2K"),
            $"2K on a 1080p desktop must explain explicit write and virtual display, got: {note1080}");
        Assert(GameLoopResolutionCatalog.DesktopWindowNote(profile2K, 16.0 / 9.0, 2560, 1440) == null, "2K on a 1440p desktop must not warn");

        var note43 = GameLoopResolutionCatalog.DesktopWindowNote(profile2K, 4.0 / 3.0, 1440, 1080);
        Assert(note43 != null && note43.Contains("2560×1920") && note43.Contains("Ultra HD 2K"),
            $"2K on a 4:3 canvas must state 2560×1920 + Ultra HD 2K, got: {note43}");

        var profile4K = new DisplayProfile { Width = 1920, Height = 1080, ClarityGear = 1 };
        var note4K = GameLoopResolutionCatalog.DesktopWindowNote(profile4K, 16.0 / 9.0, 1920, 1080);
        Assert(note4K != null && note4K.Contains("3840×2160") && note4K.Contains("4K") && note4K.Contains("Ultra HD 2K"),
            $"4K gear on a 1080p desktop must state 3840×2160 + 4K + Ultra HD 2K, got: {note4K}");
        Assert(GameLoopResolutionCatalog.DesktopWindowNote(new DisplayProfile { Width = 1440, Height = 1080 }, 4.0 / 3.0, 1440, 1080) == null,
            "A 1440×1080 request that fits the desktop must not warn");
        Assert(GameLoopDisplayMapping.ClarityForProfile(2, 1920, 1080) == 2 && GameLoopDisplayMapping.ClarityForProfile(0, 1920, 1080) == 3,
            "Clarity gear override must beat resolution-derived clarity only when set");
    });

    Check("WindowSelectionService resolves auto/aspect/ready-size/manual and warns on unsupported aspects", () =>
    {
        var phone = new DeviceProfile { Category = DeviceCategory.Phone };
        var tablet = new DeviceProfile { Category = DeviceCategory.Tablet };
        var autoPhone = WindowSelectionService.Resolve(new WindowSelection { Mode = "auto" }, phone);
        Assert(autoPhone.IsAuto && autoPhone.Profile.Id == "normal-1920x1080" && autoPhone.Profile.GameLoopAspectSupported, "Phone auto should recommend 16:9");
        var autoTablet = WindowSelectionService.Resolve(new WindowSelection { Mode = "auto" }, tablet);
        Assert(autoTablet.IsAuto && autoTablet.Profile.Id == "ipad-1920x1200", "Tablet auto should recommend 16:10");

        var aspect = WindowSelectionService.Resolve(new WindowSelection { Mode = "aspect", ProfileId = "ipad-1440x1080" }, phone);
        Assert(aspect.Profile.Width == 1440 && aspect.Profile.Height == 1080 && aspect.AspectSupported, "4:3 aspect card wrong");

        var threeTwo = WindowSelectionService.Resolve(new WindowSelection { Mode = "aspect", ProfileId = "window-3-2" }, phone);
        Assert(threeTwo.Profile.Dimensions == "1620×1080" && threeTwo.Profile.AspectLabel == "3:2" && threeTwo.AspectSupported, "3:2 window card wrong");

        var size = WindowSelectionService.Resolve(new WindowSelection { Mode = "size", ProfileId = "normal-2560x1080" }, phone);
        Assert(size.Profile.Dimensions == "2560×1080" && size.AspectLabel == "21:9", "21:9 ready size wrong");

        foreach (var id in new[] { "ipad-1720x1440", "normal-2340x1080", "normal-2400x1080" })
        {
            var unsupported = WindowSelectionService.Resolve(new WindowSelection { Mode = "size", ProfileId = id }, phone);
            Assert(!unsupported.AspectSupported && unsupported.Warning.Contains("Aspect will NOT be changed"), $"{id} must warn and skip aspect");
        }

        var manual = WindowSelectionService.Resolve(new WindowSelection { Mode = "manual", ManualWidth = 2000, ManualHeight = 1200 }, phone);
        Assert(manual.Profile.Width == 2000 && manual.Profile.Height == 1200 && manual.Profile.Dimensions == "2000×1200", "Manual size wrong");

        var store = new JsonStore(Path.Combine(tempRoot, "window-selection"));
        var svc = new WindowSelectionService(store);
        svc.Save(new WindowSelection { Mode = "size", ProfileId = "normal-2560x1080" });
        var loaded = svc.Load();
        Assert(loaded.Mode == "size" && loaded.ProfileId == "normal-2560x1080", "WindowSelection round-trip failed");
        var migrated = new WindowSelectionService(new JsonStore(Path.Combine(tempRoot, "window-migrate"))).Load("ipad-1920x1200");
        Assert(migrated.Mode == "size" && migrated.ProfileId == "ipad-1920x1200", "Existing applied profile should migrate to Window selection");
    });

    Check("UnifiedOptimizationPlanner builds live diff, warnings and PUBG request without touching GameLoop", () =>
    {
        var saved = new DisplayProfile();
        saved.Normalize();
        var pending = saved.Clone();
        pending.SetEmulatorQuality(GraphicsQuality.HD);
        Assert(pending.InGameGraphicsTarget == saved.InGameGraphicsTarget && pending.InGameFrameRateTarget == saved.InGameFrameRateTarget,
            "Emulator graphics must not change PUBG in-game targets");
        pending.Width = 2560;
        pending.Height = 1440;
        pending.InGameGraphicsTarget = "Ultra HDR";
        pending.InGameLobbyGraphicsTarget = "Auto";
        pending.InGameFrameRateTarget = "Ultra Extreme";
        pending.InGameLobbyFrameRateTarget = "Auto";
        pending.Normalize();

        var phone = new DeviceProfile { Category = DeviceCategory.Phone };
        var savedWindow = new WindowSelection { Mode = "size", ProfileId = "normal-1920x1080" };
        var pendingWindow = new WindowSelection { Mode = "size", ProfileId = "normal-2340x1080" };
        var diffs = UnifiedOptimizationPlanner.BuildLiveDiff(saved, pending, savedWindow, pendingWindow, phone);
        Assert(diffs.Any(d => d.Key == "Render Resolution"), "Resolution diff missing");
        Assert(diffs.Any(d => d.Key == "Emulator Graphics"), "Emulator graphics diff missing");
        Assert(diffs.Any(d => d.Key == "In-game Graphics Target"), "In-game graphics diff missing");
        Assert(diffs.Any(d => d.Key == "Window"), "Window diff missing");

        var gearPending = pending.Clone();
        gearPending.ClarityGear = 5;
        var gearDiffs = UnifiedOptimizationPlanner.BuildLiveDiff(saved, gearPending, savedWindow, savedWindow, phone);
        Assert(gearDiffs.Any(d => d.Key == "GameLoop Quality (clarity gear)"), "Clarity gear diff missing");

        var req = UnifiedOptimizationPlanner.BuildPubgRequest(pending);
        Assert(req != null && req.Quality == 6 && req.FrameRate == 8 && req.LobbyQuality == 6 && req.LobbyFrameRate == 8,
            "Lobby Auto should fall back to Match in planner request");
        var auto = new DisplayProfile();
        auto.Normalize();
        Assert(UnifiedOptimizationPlanner.BuildPubgRequest(auto) == null, "Auto PUBG targets must not build an ADB request");

        var warnings = UnifiedOptimizationPlanner.BuildWarnings(pending, pendingWindow, phone, RenderApi.Vulkan, "NVIDIA GeForce RTX 3060", true, false);
        Assert(warnings.Any(w => w.Contains("Aspect will NOT be changed")), "Unsupported aspect warning missing");
        Assert(warnings.Any(w => w.Contains("keymap auto-apply is OFF")), "Keymap off warning missing");
        Assert(warnings.Any(w => w.Contains("PUBG GRAPHICS (experimental)")), "PUBG ADB note missing");

        var blockedWarnings = UnifiedOptimizationPlanner.BuildWarnings(pending, savedWindow, phone, RenderApi.OpenGLPlus, "NVIDIA GeForce GTX 1050 Ti", false, true);
        Assert(blockedWarnings.Any(w => w.Contains("GTX 1060")), "Blocked 2K warning missing");

        var capWarnings = UnifiedOptimizationPlanner.BuildWarnings(pending, pendingWindow, phone, RenderApi.Vulkan, "NVIDIA GeForce RTX 3060", false, true, 1920, 1080);
        Assert(capWarnings.Any(w => w.Contains("Desktop note")), "Desktop window note missing for 2K on a 1080p desktop");
        var manualGearWarnings = UnifiedOptimizationPlanner.BuildWarnings(gearPending, savedWindow, phone, RenderApi.Vulkan, "NVIDIA GeForce RTX 3060", false, true, 3840, 2160);
        Assert(manualGearWarnings.Any(w => w.Contains("clarity gear is set manually")), "Manual clarity gear warning missing");
        Assert(manualGearWarnings.Any(w => w.Contains("1280×720") && w.Contains("SD 720P")), "Manual gear warning must show target size and Gaming Resolution");
    });

    Check("Coming Soon locks clarity 4K/2K and Extreme HDR and sanitizes stale values", () =>
    {
        Assert(DisplayProfile.IsClarityGearComingSoon(1) && DisplayProfile.IsClarityGearComingSoon(2), "4K/2K clarity gears must be locked");
        Assert(!DisplayProfile.IsClarityGearComingSoon(0) && !DisplayProfile.IsClarityGearComingSoon(3) &&
               !DisplayProfile.IsClarityGearComingSoon(4) && !DisplayProfile.IsClarityGearComingSoon(5),
            "Auto/1080p/900p/720p clarity gears must stay available");
        Assert(DisplayProfile.IsInGameQualityComingSoon("Extreme HDR") && DisplayProfile.IsInGameQualityComingSoon("extreme hdr"),
            "Extreme HDR must be locked case-insensitively");
        Assert(!DisplayProfile.IsInGameQualityComingSoon("HDR") && !DisplayProfile.IsInGameQualityComingSoon("Ultra HDR") &&
               !DisplayProfile.IsInGameQualityComingSoon("Ultra HD"),
            "HDR and Ultra HDR must remain available");

        var p = new DisplayProfile
        {
            Width = 3840,
            Height = 2160,
            MatchFps = 120,
            ClarityGear = 2,
            InGameGraphicsTarget = "Extreme HDR",
            InGameFrameRateTarget = "Ultra Extreme",
            InGameLobbyGraphicsTarget = "Extreme HDR",
            InGameLobbyFrameRateTarget = "Extreme"
        };
        p.Normalize();
        Assert(p.SanitizeComingSoonSelections(), "Sanitize must report a change for locked selections");
        Assert(p.ClarityGear == 0 && p.InGameGraphicsTarget == "Auto" && p.InGameLobbyGraphicsTarget == "Auto",
            "Locked selections must reset to Auto");
        Assert(p.Width == 3840 && p.Height == 2160 && p.MatchFps == 120 &&
               p.InGameFrameRateTarget == "Ultra Extreme" && p.InGameLobbyFrameRateTarget == "Extreme",
            "Safe fields must be preserved");
        Assert(!p.SanitizeComingSoonSelections(), "Sanitize must be idempotent");

        var unlocked = new DisplayProfile { ClarityGear = 5, InGameGraphicsTarget = "Ultra HDR", InGameLobbyGraphicsTarget = "HDR" };
        unlocked.Normalize();
        Assert(!unlocked.SanitizeComingSoonSelections() && unlocked.ClarityGear == 5 &&
               unlocked.InGameGraphicsTarget == "Ultra HDR" && unlocked.InGameLobbyGraphicsTarget == "HDR",
            "Unlocked selections must not be modified");

        var extremeHdr = new DisplayProfile { InGameGraphicsTarget = "Extreme HDR", InGameFrameRateTarget = "Ultra Extreme" };
        extremeHdr.Normalize();
        Assert(UnifiedOptimizationPlanner.BuildPubgRequest(extremeHdr) == null,
            "Extreme HDR must never build an Active.sav patch request");
        var extremeLobby = new DisplayProfile
        {
            InGameGraphicsTarget = "Ultra HDR",
            InGameLobbyGraphicsTarget = "Extreme HDR",
            InGameFrameRateTarget = "Ultra Extreme"
        };
        extremeLobby.Normalize();
        Assert(UnifiedOptimizationPlanner.BuildPubgRequest(extremeLobby) == null,
            "Extreme HDR lobby target must never build an Active.sav patch request");
        var ultra = new DisplayProfile { InGameGraphicsTarget = "Ultra HDR", InGameFrameRateTarget = "Ultra Extreme" };
        ultra.Normalize();
        Assert(UnifiedOptimizationPlanner.BuildPubgRequest(ultra)?.Quality == 6, "Ultra HDR must still build a valid request");

        var lockedClarity = new DisplayProfile { Width = 1920, Height = 1080, ClarityGear = 2 };
        lockedClarity.Normalize();
        var lockWarnings = UnifiedOptimizationPlanner.BuildWarnings(
            lockedClarity, new WindowSelection { Mode = "auto" }, new DeviceProfile { Category = DeviceCategory.Phone },
            RenderApi.Vulkan, "NVIDIA GeForce RTX 3060", false, true);
        Assert(lockWarnings.Any(w => w.Contains("locked (Coming Soon)")), "Locked clarity gear warning missing");
        Assert(!lockWarnings.Any(w => w.Contains("clarity gear is set manually")),
            "Locked gear must not be reported as a manual override that will be applied");

        var pendingExtreme = new PendingPubgApply { Quality = 7, FrameRate = 8, LobbyQuality = 7, LobbyFrameRate = 8 };
        Assert(!pendingExtreme.IsValid(), "Queued Extreme HDR patch must be rejected");
        var pendingUltra = new PendingPubgApply { Quality = 6, FrameRate = 8, LobbyQuality = 6, LobbyFrameRate = 8 };
        Assert(pendingUltra.IsValid(), "Queued Ultra HDR patch must remain valid");
    });

    Check("Quick display presets never expose 4K and QAuto keeps emulator profile separate", () =>
    {
        Assert(PresetCatalog.QuickDisplayPresets.All(p => p.Width <= 2560 && p.Height <= 1440), "Quick presets must not expose 4K");
        var ultra = PresetCatalog.QuickDisplayPresets.First(p => p.Id == "quick-ultra");
        Assert(ultra.Width == 2560 && ultra.Height == 1440 && ultra.InGameQuality == "Ultra HDR" && ultra.InGameFrameRate == "Ultra Extreme" && ultra.EmulatorFpsCap == 120,
            "quick-ultra should be 2K Ultra HDR 120 FPS");
        var p = new DisplayProfile { Width = 1920, Height = 1080, Quality = GraphicsQuality.Balanced, InGameGraphicsTarget = "HDR", InGameFrameRateTarget = "Ultra Extreme" };
        p.SetEmulatorQuality(GraphicsQuality.Auto);
        Assert(p.Quality == GraphicsQuality.Auto && p.Width == 1920 && p.InGameGraphicsTarget == "HDR" && p.InGameFrameRateTarget == "Ultra Extreme",
            "Auto emulator quality must not touch resolution or PUBG targets");
    });

    Check("New Window, resolution and live preview localization keys exist in EN and AR", () =>
    {
        var L = new LocalizationService();
        var required = new[]
        {
            "Display.WindowSection", "Display.WindowNote", "Display.WindowAuto", "Display.WindowAutoSubPhone",
            "Display.WindowAutoSubTablet", "Display.WindowAspectSub", "Display.WindowManual", "Display.WindowManualBtn",
            "Display.WindowEditButtons", "Display.WindowPreview", "Display.WindowWarning", "Display.WindowManualInvalid",
            "Display.WindowSizeNoPreset", "Display.WindowNoPreset", "Display.WindowKeymapOff", "Display.ResSdSub",
            "Display.ResHdSub", "Display.Res2KSub", "Display.PubgAdbConsent", "Display.LivePreviewTitle",
            "Display.LivePreviewEmpty", "Display.LivePreviewHint", "Display.Discard",
            "Display.ClarityGear", "Display.ClarityAuto", "Display.Clarity4K", "Display.Clarity2K",
            "Display.Clarity1080", "Display.Clarity900", "Display.Clarity720",
            "Display.ComingSoon", "Display.ClarityComingSoonNote", "Display.PubgComingSoonNote",
            "Input.PerspEditing", "Input.PerspEditingHint"
        };
        foreach (var key in required)
        {
            Assert(L.EnglishKeys.Contains(key), $"Missing EN key {key}");
            Assert(L.ArabicKeys.Contains(key), $"Missing AR key {key}");
        }
    });

    Check("Display GPU compatibility options appear in preview diff", () =>
    {
        var saved = new DisplayProfile();
        var changed = saved.Clone();
        changed.RenderOptimizeEnabled = false;
        changed.LocalShaderCacheEnabled = false;
        changed.DisableFullscreenOptimizations = false;
        var diffs = DisplayConfigService.DiffProfiles(saved, changed);
        Assert(diffs.Any(d => d.Key == "GameLoop Render Optimization"), "Render optimization diff missing");
        Assert(diffs.Any(d => d.Key == "GameLoop Local Shader Cache"), "Local shader cache diff missing");
        Assert(diffs.Any(d => d.Key == "Disable Fullscreen Optimizations"), "Fullscreen optimization diff missing");
        var clone = changed.Clone();
        Assert(!clone.RenderOptimizeEnabled && !clone.LocalShaderCacheEnabled && !clone.DisableFullscreenOptimizations,
            "Engine option flags must survive Clone");
    });

    Check("PresetCatalog certified devices carry real documented specs", () =>
    {
        var devices = PresetCatalog.DevicePresets;
        Assert(devices.Count >= 6, $"Expected at least 6 certified devices, got {devices.Count}");
        Assert(devices.Any(d => d.Category == DeviceCategory.Tablet), "Expected a certified tablet");
        Assert(devices.Select(d => d.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() == devices.Count, "Duplicate device preset ids");
        foreach (var d in devices)
        {
            Assert(d.IsPreset, $"{d.Name} must be marked preset");
            Assert(!string.IsNullOrWhiteSpace(d.Manufacturer) && !string.IsNullOrWhiteSpace(d.Model) &&
                   !string.IsNullOrWhiteSpace(d.Board) && !string.IsNullOrWhiteSpace(d.Chipset) &&
                   !string.IsNullOrWhiteSpace(d.SpecNote), $"{d.Name} is missing documented identifiers/specs");
            Assert(d.PhysicalCpuCores > 0 && d.PhysicalRamMb > 0, $"{d.Name} is missing physical specs");
            Assert(d.CpuCores >= 1 && d.CpuCores <= d.PhysicalCpuCores, $"{d.Name} emulator cores exceed physical cores");
            Assert(d.RamMb >= 1024 && d.RamMb <= d.PhysicalRamMb, $"{d.Name} emulator RAM exceeds physical RAM");
        }
    });

    Check("DeviceProfileService saves, reloads and deletes custom devices", () =>
    {
        var store = new JsonStore(Path.Combine(tempRoot, "custom-device"));
        var svc = new DeviceProfileService(store);
        var invalid = svc.SaveCustomDevice(new DeviceProfile { Manufacturer = "", Model = "X", Board = "b" });
        Assert(!invalid.IsValid, "Missing manufacturer must be rejected");

        var custom = new DeviceProfile
        {
            Manufacturer = " Xiaomi ",
            Model = "23127PN0CG",
            Board = "houji",
            Chipset = "Snapdragon 8 Gen 3",
            SpecNote = "China variant",
            CpuCores = 999,
            RamMb = 999999
        };
        var ok = svc.SaveCustomDevice(custom);
        Assert(ok.IsValid, "Valid custom device should save");
        Assert(custom.Id == "custom-xiaomi-23127pn0cg", $"Unexpected custom id {custom.Id}");
        Assert(custom.Category == DeviceCategory.Custom && !custom.IsPreset, "Custom device flags wrong");
        Assert(custom.Name == "Xiaomi 23127PN0CG", $"Unexpected default name {custom.Name}");
        Assert(custom.CpuCores == Math.Max(1, Environment.ProcessorCount) && custom.RamMb == 32768, "Custom allocation not clamped");

        var loaded = svc.LoadCustomDevices();
        Assert(loaded.Count == 1 && loaded[0].Model == "23127PN0CG" && loaded[0].Board == "houji", "Custom device did not reload");

        svc.SaveCustomDevice(custom.Clone());
        Assert(svc.LoadCustomDevices().Count == 1, "Saving same custom id must replace, not duplicate");

        Assert(svc.DeleteCustomDevice(custom.Id), "Delete should report success");
        Assert(svc.LoadCustomDevices().Count == 0, "Custom device still listed after delete");
        Assert(!svc.DeleteCustomDevice(custom.Id), "Deleting again should report false");
    });

    Check("UnifiedOptimizationPlanner diffs emulator CPU/RAM allocation", () =>
    {
        var display = new DisplayProfile();
        var windowSel = new WindowSelection { Mode = "auto" };
        var savedDevice = PresetCatalog.DevicePresets[0].Clone();
        var pendingDevice = PresetCatalog.DevicePresets[1].Clone();
        pendingDevice.CpuCores = Math.Max(1, pendingDevice.CpuCores - 2);
        pendingDevice.RamMb = Math.Max(2048, pendingDevice.RamMb - 2048);
        var diffs = UnifiedOptimizationPlanner.BuildLiveDiff(display, display, windowSel, windowSel, pendingDevice, savedDevice);
        Assert(diffs.Any(d => d.Key == "Device profile"), "Device identity diff missing");
        Assert(diffs.Any(d => d.Key == "Emulator CPU cores"), "CPU cores diff missing");
        Assert(diffs.Any(d => d.Key == "Emulator RAM (MB)"), "RAM diff missing");
        var unchanged = UnifiedOptimizationPlanner.BuildLiveDiff(display, display, windowSel, windowSel, savedDevice, savedDevice);
        Assert(unchanged.Count == 0, $"Unchanged staged state must have no diffs, got {unchanged.Count}");
    });

    Check("Engine priority and logical CPU settings persist and parse", () =>
    {
        var store = new JsonStore(Path.Combine(tempRoot, "boost-settings"));
        var settings = new AppSettings
        {
            EnginePriority = "High",
            LogicalCpusSpec = "0-3, 6",
            PreventPowerThrottling = false,
            ApplySessionSettingsOnOptimize = true
        };
        store.Save("settings.json", settings);
        var loaded = store.Load("settings.json", () => new AppSettings());
        Assert(loaded.EnginePriority == "High" && loaded.LogicalCpusSpec == "0-3, 6" && !loaded.PreventPowerThrottling,
            "Priority/CPU/throttle settings did not round-trip");
        var mask = SystemIntegrationService.ParseLogicalCpuSpec(loaded.LogicalCpusSpec, 8);
        Assert(mask == 0b1001111L, $"Unexpected mask for '0-3, 6': {mask}");
        Assert(SystemIntegrationService.ParseLogicalCpuSpec("", 8) == 0, "Empty CPU spec must mean automatic");
        var opts = new BoostOptions { PriorityLevel = loaded.EnginePriority };
        Assert(opts.PriorityLevel == "High", "BoostOptions must carry the stored priority level");
    });

    Check("FrameStabilityService analyzes frame stability read-only", () =>
    {
        var report = FrameStabilityService.Analyze();
        Assert(report.TotalRamGb > 0 && report.FreeRamGb >= 0, "RAM readings invalid");
        Assert(!string.IsNullOrWhiteSpace(report.PowerPlanName), "Power plan name missing");
        var top = report.TopConsumers ?? [];
        Assert(report.TopConsumers != null && report.GameLoopProcessCount >= 0, "Process scan missing");
        Assert(top.All(c => c.WorkingSetMb >= 150 && c.Instances >= 1), "Top consumers filter wrong");
    });

    Check("New Device, Engine and Boost Lab localization keys exist in EN and AR", () =>
    {
        var L = new LocalizationService();
        var required = new[]
        {
            "Display.TabWindow", "Display.EngineNote", "Display.GpuOptionsTitle", "Display.RenderOptimize",
            "Display.ShaderCache", "Display.DisableFso", "Display.GpuOptionsNote", "Display.AllocationTitle",
            "Display.AllocationNote", "Display.AllocationCores", "Display.AllocationRam", "Display.AllocationReset",
            "Device.Desc", "Device.SelectedNote", "Device.AllocationMoved", "Device.CertifiedTitle", "Device.CertifiedNote",
            "Device.CustomTitle", "Device.CustomNote", "Device.CustomManufacturer", "Device.CustomModel", "Device.CustomBoard",
            "Device.CustomName", "Device.CustomChipset", "Device.CustomSpec", "Device.SaveCustom", "Device.SavedCustom",
            "Device.NoCustom", "Device.CustomRequired", "Device.SavedCustomOk", "Device.CopiedToCustom",
            "Device.CurrentAllocation", "Device.SelectedAllocation", "Device.HeadroomOk", "Device.Select",
            "Device.SelectedTag", "Device.CopyToCustom", "Device.Delete", "Device.BadgePhone", "Device.BadgeTablet",
            "Device.BadgeCustom", "Device.Picked", "Device.DeletedCustom", "Device.Refreshed",
            "Boost.StabilityTitle", "Boost.StabilityDesc", "Boost.Analyze", "Boost.GameMode", "Boost.AppModes",
            "Boost.SecurityOpen", "Boost.StabilityLimits",
            "Boost.PowerPlanMode", "Boost.PowerPlanHigh", "Boost.PowerPlanUltimate", "Boost.PowerPlanHint"
        };
        foreach (var key in required)
        {
            Assert(L.EnglishKeys.Contains(key), $"Missing EN key {key}");
            Assert(L.ArabicKeys.Contains(key), $"Missing AR key {key}");
        }
    });

    Check("GameLoopDetector classifies ambiguous process names only under GameLoop paths", () =>
    {
        Assert(GameLoopDetector.IsAmbiguousProcessName("AndroidEmulator"), "AndroidEmulator must be ambiguous");
        Assert(GameLoopDetector.IsAmbiguousProcessName("aow_exe"), "aow_exe must be ambiguous");
        Assert(GameLoopDetector.IsGameLoopProcessName("GameLoopEmulator"), "Unique GameLoop name must match");
        Assert(GameLoopDetector.IsGameLoopProcessName("GameService_x86_global"), "GameService must match");
        Assert(!GameLoopDetector.IsGameLoopProcessName("AndroidEmulator"), "Ambiguous name must not pass name-only check");
        Assert(!GameLoopDetector.IsGameLoopProcess("AndroidEmulator", @"C:\Program Files\OtherEmu\AndroidEmulator.exe"),
            "Unrelated emulator must never be treated as GameLoop");
        Assert(GameLoopDetector.IsGameLoopProcess("AndroidEmulator", @"C:\Program Files\Tencent\GameLoop\AndroidEmulator.exe"),
            "GameLoop-path ambiguous process must be accepted");
        Assert(GameLoopDetector.IsGameLoopProcess("aow_exe", @"D:\TxGameAssistant\2.0\aow_exe.exe"),
            "TxGameAssistant path must be accepted");
        Assert(GameLoopDetector.IsUnderGameLoopPath(@"C:\Users\x\AppData\Roaming\Tencent\GameLoop\foo.exe"),
            "Tencent\\GameLoop path must be accepted");
        Assert(!GameLoopDetector.IsGameLoopProcess("notepad", @"C:\Windows\notepad.exe"), "Unrelated process rejected");
    });

    Check("GameLoopDetector sanitizes direct-launch tokens and rejects icon path traversal", () =>
    {
        var hostile = GameLoopDetector.BuildDirectLaunchArgs("com.tencent.ig\"; calc & \"..", "evil\";.exe");
        Assert(!hostile.Contains(';') && !hostile.Contains('&') && !hostile.Contains(".."),
            $"Hostile launch args not sanitized: {hostile}");
        Assert(GameLoopDetector.BuildDirectLaunchArgs(null!, "") == "--from \"2\" --launch-pkg-name \"com.tencent.ig\" --launch-proc-name \"GameLoopEmulator.exe\"",
            "Empty tokens must fall back to safe defaults");
        Assert(GameLoopDetector.GetGameIconPath("../../evil") == null, "Traversal package must return null");
        Assert(GameLoopDetector.GetGameIconPath("com.tencent.ig/../evil") == null, "Mixed-separator package must return null");
        Assert(GameLoopDetector.GetGameIconPath("") == null, "Empty package must return null");
    });

    Check("SystemIntegrationService rejects invalid desktop shortcut names", () =>
    {
        Assert(!SystemIntegrationService.CreateDesktopShortcut("..\\evil", "cmd.exe").Ok, "Traversal shortcut must fail");
        Assert(!SystemIntegrationService.CreateDesktopShortcut("bad/name", "cmd.exe").Ok, "Slash shortcut must fail");
        Assert(!SystemIntegrationService.CreateDesktopShortcut("", "cmd.exe").Ok, "Empty shortcut must fail");
        Assert(!SystemIntegrationService.CreateDesktopShortcut(new string('a', 120), "cmd.exe").Ok, "Oversized shortcut must fail");
        Assert(!SystemIntegrationService.RemoveDesktopShortcut("..\\evil"), "Traversal remove must return false");
    });

    Check("JsonStore rejects path traversal and malformed JSON safely", () =>
    {
        var store = new JsonStore(Path.Combine(tempRoot, "safe-store"));
        var threwTraversal = false;
        try { store.GetPath("..", "escape.json"); } catch (ArgumentException) { threwTraversal = true; }
        Assert(threwTraversal, "Relative traversal must throw");
        var threwRooted = false;
        try { store.GetPath(Path.Combine(tempRoot, "abs.json")); } catch (ArgumentException) { threwRooted = true; }
        Assert(threwRooted, "Rooted path must throw");
        Assert(store.GetPath("nested", "file.json").StartsWith(store.BaseDirectory, StringComparison.OrdinalIgnoreCase),
            "Valid relative path must stay inside the store");
        Assert(store.Deserialize<KeymapLayout>("{not valid json") == null, "Malformed JSON must return null");
        Assert(store.Deserialize<KeymapLayout>("null") == null, "JSON null must return null");
    });

    Check("JsonStore concurrent saves never collide or leave temp files", () =>
    {
        var dir = Path.Combine(tempRoot, "concurrent-store");
        var store = new JsonStore(dir);
        var errors = new List<string>();
        var tasks = Enumerable.Range(0, 8).Select(worker => Task.Run(() =>
        {
            for (var i = 0; i < 25; i++)
            {
                try
                {
                    store.Save("shared.json", new WindowSelection { Mode = "manual", ManualWidth = 1000 + worker, ManualHeight = 700 + i });
                }
                catch (Exception ex)
                {
                    lock (errors) errors.Add(ex.Message);
                }
            }
        })).ToArray();
        Task.WaitAll(tasks);
        Assert(errors.Count == 0, $"Concurrent save failed: {string.Join("; ", errors)}");
        Assert(store.Load("shared.json", () => new WindowSelection()).Mode == "manual", "Final file must be valid JSON");
        Assert(Directory.GetFiles(dir, "*.tmp").Length == 0, "Temp files must not be left behind");
    });

    Check("StorageBackupService deletion only removes verified backup folders", () =>
    {
        var store = new JsonStore(Path.Combine(tempRoot, "bkp-delete-store"));
        var svc = new StorageBackupService(store);
        var src = Path.Combine(tempRoot, "bkp-delete-src");
        Directory.CreateDirectory(src);
        File.WriteAllText(Path.Combine(src, "data.bin"), "payload");

        // Tampered record pointing at a folder with a fake manifest must NOT delete that folder.
        var victim = Path.Combine(tempRoot, "victim-folder");
        Directory.CreateDirectory(victim);
        File.WriteAllText(Path.Combine(victim, "_nitro_manifest.sha256"), "fake-manifest");
        File.WriteAllText(Path.Combine(victim, "keep.txt"), "important");
        store.Save("backups.json", new List<BackupRecord>
        {
            new() { Id = "evil", BackupPath = victim, ManifestSha256 = new string('0', 64), FileCount = 0 }
        });
        svc.DeleteBackupRecord("evil", deleteFiles: true);
        Assert(Directory.Exists(victim) && File.Exists(Path.Combine(victim, "keep.txt")), "Tampered backup path must not be deleted");
        Assert(svc.ListBackups().All(r => r.Id != "evil"), "Tampered record should still be removed from the list");

        // A genuine backup is deleted together with its verified folder.
        var rec = svc.CreateBackupAsync(src, Path.Combine(tempRoot, "bkp-delete-dest"), "Valid", "PUBG").GetAwaiter().GetResult();
        Assert(Directory.Exists(rec.BackupPath), "Backup folder must exist after creation");
        svc.DeleteBackupRecord(rec.Id, deleteFiles: true);
        Assert(!Directory.Exists(rec.BackupPath), "Verified backup folder must be deleted");
        Assert(svc.ListBackups().All(r => r.Id != rec.Id), "Deleted record must be removed");
    });

    Check("StorageBackupService cleans partial folders and rejects duplicate manifest entries", () =>
    {
        var store = new JsonStore(Path.Combine(tempRoot, "bkp-partial-store"));
        var svc = new StorageBackupService(store);
        var src = Path.Combine(tempRoot, "bkp-partial-src");
        Directory.CreateDirectory(src);
        File.WriteAllText(Path.Combine(src, "a.bin"), "aaa");
        File.WriteAllText(Path.Combine(src, "b.bin"), "bbb");
        var destRoot = Path.Combine(tempRoot, "bkp-partial-dest");

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        var threw = false;
        try { svc.CreateBackupAsync(src, destRoot, "Cancelled", "test", null, cancelled.Token).GetAwaiter().GetResult(); }
        catch (OperationCanceledException) { threw = true; }
        catch (Exception) { threw = true; }
        Assert(threw, "Cancelled backup must not report success");
        Assert(!Directory.Exists(destRoot) || Directory.GetDirectories(destRoot).Length == 0,
            "Cancelled backup must not leave a partial folder");

        var rec = svc.CreateBackupAsync(src, Path.Combine(tempRoot, "bkp-dup-dest"), "Dup", "test").GetAwaiter().GetResult();
        var manifestPath = Path.Combine(rec.BackupPath, "_nitro_manifest.sha256");
        var firstLine = File.ReadAllLines(manifestPath)[0];
        var tampered = firstLine + "\n" + firstLine + "\n";
        File.WriteAllText(manifestPath, tampered);
        rec.ManifestSha256 = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(tampered)));
        rec.FileCount = 2;
        var (ok, count, msg) = svc.FastImportAsync(rec, Path.Combine(tempRoot, "bkp-dup-out")).GetAwaiter().GetResult();
        Assert(!ok && count == 0 && msg.Contains("duplicate", StringComparison.OrdinalIgnoreCase),
            $"Duplicate manifest entries must be rejected, got ok={ok} msg={msg}");
    });

    Check("MouseAndKeymapService sanitizes malformed layouts and imports", () =>
    {
        var store = new JsonStore(Path.Combine(tempRoot, "keymap-sanitize"));
        var svc = new MouseAndKeymapService(store, null);
        var layout = new KeymapLayout
        {
            Bindings = Enumerable.Range(0, 300).Select(i => new KeyBindingPin
            {
                Id = new string('x', 300),
                KeyLabel = new string('k', 100),
                XPercent = i == 0 ? -40 : 50,
                YPercent = i == 0 ? 400 : 50,
                SizePercent = i == 0 ? double.NaN : 100
            }).ToList()
        };
        var clean = MouseAndKeymapService.SanitizeLayout(layout);
        Assert(clean.Bindings.Count == 250, $"Binding count must be capped at 250, got {clean.Bindings.Count}");
        Assert(clean.Bindings[0].Id.Length <= 64 && clean.Bindings[0].KeyLabel.Length <= 24, "Labels must be truncated");
        Assert(clean.Bindings[0].XPercent is >= 0 and <= 100 && clean.Bindings[0].YPercent is >= 0 and <= 100,
            "Pins must be clamped into 0..100");
        Assert(!double.IsNaN(clean.Bindings[0].SizePercent), "NaN size must be repaired");

        var nulls = new KeymapLayout { Bindings = null! };
        Assert(MouseAndKeymapService.SanitizeLayout(nulls).Bindings != null, "Null bindings must become an empty list");

        var badImport = Path.Combine(tempRoot, "bad-keymap.json");
        File.WriteAllText(badImport, "{broken");
        Assert(svc.ImportKeymap(badImport) == null, "Malformed import must return null");
        Assert(svc.ImportKeymap(Path.Combine(tempRoot, "missing-keymap.json")) == null, "Missing import must return null");

        var backupPath = store.GetPath("keymap_active_original.json");
        File.WriteAllText(backupPath, "{broken");
        Assert(!svc.RestoreOriginalActiveKeymap(), "Corrupt original backup must not restore or throw");
    });

    Check("SessionGuard keeps failed restores pending for retry instead of marking restored", () =>
    {
        var store = new JsonStore(Path.Combine(tempRoot, "guard-fail-store"));
        var journal = new NitroTac.Core.Models.SessionSnapshot
        {
            IsActive = true,
            Restored = false,
            PowerPlanChanged = true,
            OriginalPowerPlanGuid = "not-a-guid",
            AppliedTweaks = ["Power plan: High Performance"]
        };
        store.Save("session_guard_journal.json", journal);
        var guard = new SessionGuardService(store);
        var summary = guard.StopAndRestore();
        var after = guard.LoadPendingSession();
        Assert(after is { Restored: false, IsActive: true }, "Failed restore must stay pending");
        Assert(after!.RestoreAttempts == 1, $"RestoreAttempts must be 1, got {after.RestoreAttempts}");
        Assert(!string.IsNullOrWhiteSpace(after.LastRestoreFailure) && after.LastRestoreFailure.Contains("power plan"),
            "LastRestoreFailure must name the failed item");
        Assert(guard.HasPendingUnrestoredSession(), "Pending session must remain detectable");
        Assert(summary.Contains("Could not restore", StringComparison.OrdinalIgnoreCase), $"Summary must be honest: {summary}");
        guard.Dispose();
    });

    Check("RestoreMouseState verifies via read-back when current settings already match", () =>
    {
        var (currentParams, currentSpeed, _) = MouseAndKeymapService.ReadWindowsMouseState();
        Assert(MouseAndKeymapService.RestoreMouseState(currentParams, currentSpeed),
            "RestoreMouseState must report success when the current mouse state already matches the original snapshot");
    });

    Check("WindowSelectionService falls back to Auto when saved profile is unknown", () =>
    {
        var phone = new DeviceProfile();
        var size = WindowSelectionService.Resolve(new WindowSelection { Mode = "size", ProfileId = "ghost-9999x9999" }, phone);
        Assert(size.IsAuto && size.Selection.Mode == "auto" && size.Selection.ProfileId == null,
            "Unknown size profile must resolve to Auto selection");
        Assert(size.RecommendationReason.Contains("Unknown", StringComparison.OrdinalIgnoreCase),
            $"Reason must explain the fallback: {size.RecommendationReason}");
        var aspect = WindowSelectionService.Resolve(new WindowSelection { Mode = "aspect", ProfileId = "ghost-aspect" }, phone);
        Assert(aspect.IsAuto && aspect.Selection.Mode == "auto", "Unknown aspect profile must resolve to Auto");

        var original = new WindowSelection { Mode = "manual", ManualWidth = 99999, ManualHeight = 1 };
        _ = original.Signature();
        Assert(original.ManualWidth == 99999 && original.ManualHeight == 1, "Signature must not mutate the caller's selection");
        Assert(original.Signature() == "manual||3840x576", "Signature must use normalized values");
    });

    Check("BoostLabService lists power plans and reuses an existing Ultimate Performance plan", () =>
    {
        var plans = BoostLabService.ListPowerPlans();
        Assert(plans.Count > 0, "powercfg /list must return at least one power scheme");
        Assert(plans.All(p => Guid.TryParse(p.Guid, out _)), "Every listed power scheme must have a valid GUID");
        Assert(plans.Count(p => p.IsActive) == 1, $"Exactly one plan must be active, found {plans.Count(p => p.IsActive)}");
        var active = BoostLabService.GetActivePowerPlan();
        Assert(active.Guid != null && plans.Any(p => p.Guid.Equals(active.Guid, StringComparison.OrdinalIgnoreCase)),
            "GetActivePowerPlan must match an entry from ListPowerPlans");
        Assert(plans.Single(p => p.IsActive).Guid.Equals(active.Guid, StringComparison.OrdinalIgnoreCase),
            "Active marker from /list must match /getactivescheme");

        var first = BoostLabService.EnsureUltimatePerformancePlan(out var note1);
        if (first != null)
        {
            var installedAfterEnsure = BoostLabService.ListPowerPlans();
            Assert(installedAfterEnsure.Any(p => p.Guid.Equals(first, StringComparison.OrdinalIgnoreCase)),
                "Ultimate plan GUID must come from the installed list");
            var second = BoostLabService.EnsureUltimatePerformancePlan(out _);
            Assert(second == first, "Repeated Ultimate Performance lookup must reuse the same plan and never duplicate it");
            Assert(!string.IsNullOrWhiteSpace(note1), "Ensure must return an explanatory note");
            plans = BoostLabService.ListPowerPlans();
        }
        else
        {
            Assert(note1.Contains("could not be created", StringComparison.OrdinalIgnoreCase),
                $"Missing Ultimate plan must explain honestly: {note1}");
        }

        var highResolved = BoostLabService.ResolvePerformancePlan(false);
        Assert(plans.Any(p => p.Guid.Equals(highResolved.Guid, StringComparison.OrdinalIgnoreCase)),
            $"Resolved High mode plan must exist on this PC: {highResolved.Guid}");
        var ultimateResolved = BoostLabService.ResolvePerformancePlan(true);
        Assert(plans.Any(p => p.Guid.Equals(ultimateResolved.Guid, StringComparison.OrdinalIgnoreCase)),
            $"Resolved Ultimate mode plan must exist on this PC: {ultimateResolved.Guid}");
        Assert(!string.IsNullOrWhiteSpace(highResolved.Name) && !string.IsNullOrWhiteSpace(ultimateResolved.Name),
            "Resolved power plans must carry a display name");
    });

    Check("BoostLabService recognizes duplicated Ultimate Performance GUIDs by name and normalizes plan mode", () =>
    {
        Assert(BoostLabService.IsHighPerformancePlan("11111111-2222-3333-4444-555555555555", "Ultimate Performance"),
            "Duplicated Ultimate Performance scheme (new GUID, same name) must count as high performance");
        Assert(BoostLabService.IsHighPerformancePlan("11111111-2222-3333-4444-555555555555", "الأداء الفائق"),
            "Localized Arabic Ultimate plan name must be recognized");
        Assert(!BoostLabService.IsHighPerformancePlan("11111111-2222-3333-4444-555555555555", "Balanced"),
            "Balanced plan must not count as high performance");
        Assert(BoostLabService.NormalizePowerPlanMode("ultimate") == "ultimate", "ultimate mode must normalize");
        Assert(BoostLabService.NormalizePowerPlanMode(" ULTIMATE ") == "ultimate", "ultimate mode must be case/space tolerant");
        Assert(BoostLabService.NormalizePowerPlanMode("high") == "high", "high mode must normalize");
        Assert(BoostLabService.NormalizePowerPlanMode(null) == "high", "null mode must default to high");
        Assert(BoostLabService.NormalizePowerPlanMode("bogus") == "high", "unknown mode must default to high");
        var settings = new AppSettings();
        Assert(settings.PowerPlanMode == "high", "Default session power plan must remain High Performance");
        var opts = new BoostOptions { UseUltimatePerformance = true };
        Assert(opts.UseUltimatePerformance && opts.SwitchToHighPerfPowerPlan, "BoostOptions must carry Ultimate Performance choice");
    });

    Check("PubgInGameGraphicsService refuses backups outside its backup directory", () =>
    {
        var store = new JsonStore(Path.Combine(tempRoot, "pubg-backup-guard"));
        var svc = new PubgInGameGraphicsService(store, new GameLoopInstallInfo());
        var pointer = store.GetPath("backups", "pubg-ingame", "last-backup.txt");
        if (File.Exists(pointer)) File.Delete(pointer);

        var outside = Path.Combine(tempRoot, "outside.sav");
        File.WriteAllText(outside, "GVAS");
        svc.RememberBackup(outside);
        Assert(!File.Exists(pointer), "Outside backup path must never be remembered");

        var inside = Path.Combine(svc.BackupDirectory, "Active-test.sav");
        File.WriteAllText(inside, "GVAS");
        svc.RememberBackup(inside);
        Assert(File.Exists(pointer) && File.ReadAllText(pointer).Trim() == Path.GetFullPath(inside),
            "In-backup path must be remembered");

        File.WriteAllText(pointer, outside);
        var undo = svc.UndoLast();
        Assert(undo.Steps.All(s => !s.Contains("outside.sav", StringComparison.OrdinalIgnoreCase)),
            "Tampered pointer must never be used for restore");
    });
    Check("UpdateService parses tags, formats versions and compares releases", () =>
    {
        Assert(UpdateService.TryParseTagVersion("v3.1.0", out var v1) && UpdateService.FormatVersion(v1) == "3.1.0", $"v3.1.0 parse failed: {v1}");
        Assert(UpdateService.TryParseTagVersion("3.0.1-beta", out var v2) && v2 == new Version(3, 0, 1, 0), "Suffix tag parse failed");
        Assert(UpdateService.TryParseTagVersion("V4.2.1.7+meta", out var v3) && UpdateService.FormatVersion(v3) == "4.2.1.7", "Four-part tag parse failed");
        Assert(!UpdateService.TryParseTagVersion("nightly", out _), "Non-version tag must fail");
        Assert(!UpdateService.TryParseTagVersion("1", out _), "Single-part tag must fail");
        Assert(UpdateService.IsNewer(new Version(3, 0, 1), new Version(3, 1, 0)), "3.1.0 must be newer than 3.0.1");
        Assert(!UpdateService.IsNewer(new Version(3, 1, 0), new Version(3, 1, 0, 0)), "Equal normalized versions must not be newer");
        Assert(!UpdateService.IsNewer(new Version(4, 0, 0), new Version(3, 9, 9)), "Older release must not be newer");
        Assert(UpdateService.NormalizeVersion(new Version(3, 0)) == new Version(3, 0, 0, 0), "NormalizeVersion must pad missing parts");
    });

    Check("UpdateService.ParseLatestRelease selects installer, checksums and skips drafts", () =>
    {
        var json = """
        {"tag_name":"v3.1.0","name":"NITRO TAC 3.1.0","body":"# Notes\n- Music player","html_url":"https://github.com/Nitrodz00/NITRO-TAC/releases/tag/v3.1.0","published_at":"2026-12-24T10:00:00Z","draft":false,"prerelease":false,"assets":[{"name":"readme.txt","browser_download_url":"https://example.test/readme.txt","size":10},{"name":"NITRO_TAC_3.1.0_Setup.exe","browser_download_url":"https://example.test/setup.exe","url":"https://api.github.com/repos/Nitrodz00/NITRO-TAC/releases/assets/123","size":123456},{"name":"SHA256SUMS.txt","browser_download_url":"https://example.test/SHA256SUMS.txt","size":128}]}
        """;
        var release = UpdateService.ParseLatestRelease(json);
        Assert(release != null, "Valid release must parse");
        Assert(release!.VersionText == "3.1.0" && release.TagName == "v3.1.0" && release.Body.Contains("Music player"), "Release metadata mismatch");
        Assert(release.Installer?.Name == "NITRO_TAC_3.1.0_Setup.exe" && release.Installer.Size == 123456, "Installer asset not selected");
        Assert(release.Installer?.ApiUrl == "https://api.github.com/repos/Nitrodz00/NITRO-TAC/releases/assets/123", "Installer API URL not parsed");
        Assert(release.Checksums?.Name == "SHA256SUMS.txt" && release.PublishedAt.HasValue, "Checksum asset/published date missing");

        Assert(UpdateService.ParseLatestRelease(json.Replace("\"draft\":false", "\"draft\":true")) == null, "Draft release must be ignored");
        Assert(UpdateService.ParseLatestRelease(json.Replace("\"prerelease\":false", "\"prerelease\":true")) == null, "Prerelease must be ignored");
        Assert(UpdateService.ParseLatestRelease("{\"tag_name\":\"bad\"}") == null, "Invalid tag must return null");
    });

    Check("UpdateService.EvaluateLatest detects mandatory updates and reports invalid feeds", () =>
    {
        var json = """{"tag_name":"v3.1.0","body":"notes","assets":[{"name":"NITRO_TAC_3.1.0_Setup.exe","browser_download_url":"https://example.test/setup.exe","size":1},{"name":"SHA256SUMS.txt","browser_download_url":"https://example.test/sums","size":1}]}""";
        var available = UpdateService.EvaluateLatest(json, new Version(3, 0, 1));
        Assert(available.Success && available.UpdateAvailable && available.LatestVersionText == "3.1.0" && available.CurrentVersionText == "3.0.1",
            "Expected update available from 3.0.1 to 3.1.0");
        var upToDate = UpdateService.EvaluateLatest(json, new Version(3, 1, 0));
        Assert(upToDate.Success && !upToDate.UpdateAvailable, "Same version must not report update available");
        var bad = UpdateService.EvaluateLatest("{not-json", new Version(3, 0, 1));
        Assert(!bad.Success && !string.IsNullOrWhiteSpace(bad.Error), "Malformed JSON must fail safely");
    });

    Check("UpdateService.TryParseChecksum parses SHA256SUMS lines strictly", () =>
    {
        var hashA = new string('a', 64);
        var hashB = new string('b', 64);
        var sums = $"{hashA} *NITRO_TAC_3.1.0_Setup.exe\r\n{hashB}  other-file.exe\nnot-a-hash  NITRO_TAC_3.1.0_Setup.exe\n";
        Assert(UpdateService.TryParseChecksum(sums, "NITRO_TAC_3.1.0_Setup.exe", out var parsed) && parsed == hashA,
            "Checksum line with * prefix failed");
        Assert(!UpdateService.TryParseChecksum(sums, "missing.exe", out _), "Unknown file must not match");
        Assert(!UpdateService.TryParseChecksum("garbage", "NITRO_TAC_3.1.0_Setup.exe", out _), "Malformed sums must fail");
        Assert(!UpdateService.TryParseChecksum(null, "NITRO_TAC_3.1.0_Setup.exe", out _), "Null sums must fail");
    });

    Check("UpdateService.DownloadInstallerAsync refuses unverifiable releases before any network call", () =>
    {
        var noInstaller = new UpdateReleaseInfo { Checksums = new UpdateAsset("SHA256SUMS.txt", "https://example.test/sums", 1) };
        var r1 = UpdateService.DownloadInstallerAsync(noInstaller, Path.Combine(tempRoot, "upd1")).GetAwaiter().GetResult();
        Assert(!r1.Success && r1.Error.Contains("installer", StringComparison.OrdinalIgnoreCase), "Missing installer must fail: " + r1.Error);

        var noSums = new UpdateReleaseInfo { Installer = new UpdateAsset("NITRO_TAC_3.1.0_Setup.exe", "https://example.test/setup.exe", 1) };
        var r2 = UpdateService.DownloadInstallerAsync(noSums, Path.Combine(tempRoot, "upd2")).GetAwaiter().GetResult();
        Assert(!r2.Success && r2.Error.Contains("SHA256SUMS", StringComparison.OrdinalIgnoreCase), "Missing checksums must fail: " + r2.Error);

        var badName = new UpdateReleaseInfo
        {
            Installer = new UpdateAsset("malware.zip", "https://example.test/x.zip", 1),
            Checksums = new UpdateAsset("SHA256SUMS.txt", "https://example.test/sums", 1)
        };
        var r3 = UpdateService.DownloadInstallerAsync(badName, Path.Combine(tempRoot, "upd3")).GetAwaiter().GetResult();
        Assert(!r3.Success && r3.Error.Contains("invalid", StringComparison.OrdinalIgnoreCase), "Non-EXE installer must fail: " + r3.Error);
    });

    Check("UpdateService parses incremental patch assets and matches the base version", () =>
    {
        var json = """
        {"tag_name":"v3.2.0","body":"notes","assets":[{"name":"NITRO_TAC_3.2.0_Setup.exe","browser_download_url":"https://example.test/setup.exe","size":59000000},{"name":"NITRO_TAC_3.1.3_to_3.2.0_patch.zip","browser_download_url":"https://example.test/patch.zip","size":512000},{"name":"SHA256SUMS.txt","browser_download_url":"https://example.test/sums","size":200}]}
        """;
        var release = UpdateService.ParseLatestRelease(json);
        Assert(release != null && release.Patches.Count == 1, "Patch asset must be parsed");
        var patch = release!.FindPatchFor(new Version(3, 1, 3));
        Assert(patch != null && patch.Asset.Name == "NITRO_TAC_3.1.3_to_3.2.0_patch.zip" && patch.Asset.Size == 512000,
            "Patch must match base version 3.1.3");
        Assert(patch!.TargetVersion == new Version(3, 2, 0, 0), "Patch target version mismatch");
        Assert(release.FindPatchFor(new Version(3, 0, 1)) == null, "Patch must not apply to an older base version");
        Assert(release.FindPatchFor(new Version(3, 2, 0)) == null, "Patch must not apply to the target version");
    });

    Check("UpdateService.DownloadPatchAsync refuses unverifiable patches before any network call", () =>
    {
        var patchAsset = new UpdateAsset("NITRO_TAC_3.1.3_to_3.2.0_patch.zip", "https://example.test/patch.zip", 123);
        var noSums = new UpdateReleaseInfo();
        var r1 = UpdateService.DownloadPatchAsync(noSums, patchAsset, Path.Combine(tempRoot, "patchdl1")).GetAwaiter().GetResult();
        Assert(!r1.Success && r1.Error.Contains("SHA256SUMS", StringComparison.OrdinalIgnoreCase), "Missing checksums must fail: " + r1.Error);

        var withSums = new UpdateReleaseInfo { Checksums = new UpdateAsset("SHA256SUMS.txt", "https://example.test/sums", 1) };
        var badName = new UpdateAsset("malware.exe", "https://example.test/x.exe", 1);
        var r2 = UpdateService.DownloadPatchAsync(withSums, badName, Path.Combine(tempRoot, "patchdl2")).GetAwaiter().GetResult();
        Assert(!r2.Success && r2.Error.Contains("invalid", StringComparison.OrdinalIgnoreCase), "Non-ZIP patch must fail: " + r2.Error);
    });

    Check("DeltaUpdateService validates patch manifest, hashes and paths safely", () =>
    {
        var patchRoot = Path.Combine(tempRoot, "patchcase");
        var srcDir = Path.Combine(patchRoot, "src");
        Directory.CreateDirectory(Path.Combine(srcDir, "Assets"));
        var payload = "new-content"u8.ToArray();
        File.WriteAllBytes(Path.Combine(srcDir, "Assets", "note.txt"), payload);
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(payload)).ToLowerInvariant();
        var manifest = $$"""
        {"format":1,"version":"3.2.0","baseVersion":"3.1.3","files":[{"path":"Assets/note.txt","sha256":"{{hash}}","size":{{payload.Length}}}],"removed":["old.dll"]}
        """;
        File.WriteAllText(Path.Combine(srcDir, DeltaUpdateService.ManifestFileName), manifest);
        var zip = Path.Combine(patchRoot, "patch.zip");
        System.IO.Compression.ZipFile.CreateFromDirectory(srcDir, zip);

        var staging = Path.Combine(patchRoot, "staging");
        Assert(DeltaUpdateService.TryPreparePatch(zip, staging, new Version(3, 1, 3), new Version(3, 2, 0), out var prepared, out var error),
            "Valid patch must prepare: " + error);
        Assert(prepared != null && prepared.Files.Count == 1 && prepared.Files[0] == "Assets/note.txt", "Patch file list mismatch");
        Assert(prepared!.RemovedFiles.Count == 1 && prepared.RemovedFiles[0] == "old.dll", "Patch removed list mismatch");
        Assert(!DeltaUpdateService.TryPreparePatch(zip, Path.Combine(patchRoot, "staging2"), new Version(3, 0, 1), new Version(3, 2, 0), out _, out var baseError),
            "Mismatched base version must fail");
        Assert(baseError.Contains("base version", StringComparison.OrdinalIgnoreCase), "Base version error expected: " + baseError);

        var traversalZip = Path.Combine(patchRoot, "traversal.zip");
        using (var fs = new FileStream(traversalZip, FileMode.Create))
        using (var archive = new System.IO.Compression.ZipArchive(fs, System.IO.Compression.ZipArchiveMode.Create))
        {
            var entry = archive.CreateEntry("../evil.txt");
            using var writer = new StreamWriter(entry.Open());
            writer.Write("x");
        }
        Assert(!DeltaUpdateService.TryPreparePatch(traversalZip, Path.Combine(patchRoot, "staging3"), new Version(3, 1, 3), new Version(3, 2, 0), out _, out var unsafeError),
            "Zip slip entry must be rejected");
        Assert(unsafeError.Contains("unsafe path", StringComparison.OrdinalIgnoreCase), "Unsafe path error expected: " + unsafeError);

        var quotedInstall = Path.Combine(patchRoot, "install'dir");
        Directory.CreateDirectory(quotedInstall);
        var script = DeltaUpdateService.BuildApplyScript(prepared, quotedInstall, 1234, Path.Combine(patchRoot, "apply.log"));
        Assert(script.Contains("install''dir'") && script.Contains("Assets\\note.txt") && script.Contains("$waitPid = 1234"),
            "Apply script must quote paths and wait for the app process");
    });

    Check("DeltaUpdateService applies patch, backs up files, preserves user files and blocks double apply", () =>
    {
        var work = Path.Combine(tempRoot, "apply_ok");
        var install = Path.Combine(work, "install");
        Directory.CreateDirectory(install);
        File.WriteAllText(Path.Combine(install, "a.txt"), "old-a");
        File.WriteAllText(Path.Combine(install, "obsolete.txt"), "old-obsolete");
        File.WriteAllText(Path.Combine(install, "user.txt"), "keep-me");
        var zip = BuildPatchZipForTest(work, "ok.zip", "3.1.3", "3.2.0",
            [("a.txt", "new-a"), ("added.txt", "new-file")], ["obsolete.txt"]);
        Assert(DeltaUpdateService.TryPreparePatch(zip, Path.Combine(work, "staging"), new Version(3, 1, 3), new Version(3, 2, 0), out var prepared, out var error),
            "Valid patch must prepare: " + error);

        var first = RunApplyForTest(work, prepared!, install);
        Assert(first.Code == 0, $"Patch apply must succeed (exit {first.Code}): {first.Log}");
        Assert(File.ReadAllText(Path.Combine(install, "a.txt")) == "new-a", "Changed file was not applied");
        Assert(File.ReadAllText(Path.Combine(install, "added.txt")) == "new-file", "Added file was not copied");
        Assert(!File.Exists(Path.Combine(install, "obsolete.txt")), "Removed file still exists");
        Assert(File.ReadAllText(Path.Combine(install, "user.txt")) == "keep-me", "Unrelated user file must be preserved");
        Assert(File.Exists(Path.Combine(work, "staging", "_backup", "a.txt")) &&
               File.ReadAllText(Path.Combine(work, "staging", "_backup", "a.txt")) == "old-a",
            "Original changed file must be backed up");
        Assert(File.Exists(Path.Combine(work, "staging", "_backup", "obsolete.txt")),
            "Original removed file must be backed up");
        Assert(File.Exists(Path.Combine(install, DeltaUpdateService.MarkerFileName)), "Update marker must be written after apply");
        Assert(first.Log.Contains("OK", StringComparison.Ordinal), "Apply log must contain OK");

        File.WriteAllText(Path.Combine(install, "a.txt"), "user-edited-after-update");
        var second = RunApplyForTest(work, prepared!, install);
        Assert(second.Code == 0, $"Double apply must exit 0 (exit {second.Code}): {second.Log}");
        Assert(second.Log.Contains("ALREADY APPLIED", StringComparison.Ordinal), "Double apply must be detected: " + second.Log);
        Assert(File.ReadAllText(Path.Combine(install, "a.txt")) == "user-edited-after-update",
            "Double apply must not overwrite already-updated files");
    });

    Check("DeltaUpdateService blocks wrong base version, missing source, modified source and unsafe target paths", () =>
    {
        var work = Path.Combine(tempRoot, "apply_guard");
        var install = Path.Combine(work, "install");
        Directory.CreateDirectory(install);
        File.WriteAllText(Path.Combine(install, "a.txt"), "old-a");

        var wrongBaseZip = BuildPatchZipForTest(work, "wrongbase.zip", "3.1.2", "3.2.0", [("a.txt", "new-a")]);
        Assert(!DeltaUpdateService.TryPreparePatch(wrongBaseZip, Path.Combine(work, "stg_wrong"), new Version(3, 1, 3), new Version(3, 2, 0), out _, out var baseError),
            "Wrong base version must be rejected");
        Assert(baseError.Contains("base version", StringComparison.OrdinalIgnoreCase), "Wrong base error expected: " + baseError);

        var missingZip = BuildPatchZipForTest(work, "missing.zip", "3.1.3", "3.2.0", [("a.txt", "new-a"), ("missing.txt", "x")]);
        Assert(DeltaUpdateService.TryPreparePatch(missingZip, Path.Combine(work, "stg_missing"), new Version(3, 1, 3), new Version(3, 2, 0), out var missingPrepared, out var missingError),
            "Missing-source fixture must prepare: " + missingError);
        File.Delete(Path.Combine(missingPrepared!.StagingDirectory, "missing.txt"));
        var missingRun = RunApplyForTest(work, missingPrepared, install);
        Assert(missingRun.Code == 1, $"Missing source must fail (exit {missingRun.Code}): {missingRun.Log}");
        Assert(missingRun.Log.Contains("ROLLED BACK", StringComparison.Ordinal), "Missing source must roll back: " + missingRun.Log);
        Assert(File.ReadAllText(Path.Combine(install, "a.txt")) == "old-a", "Rollback after missing source must restore overwritten file");
        Assert(!File.Exists(Path.Combine(install, DeltaUpdateService.MarkerFileName)), "Failed apply must not write marker");

        var modifiedZip = BuildPatchZipForTest(work, "modified.zip", "3.1.3", "3.2.0", [("a.txt", "new-a")]);
        Assert(DeltaUpdateService.TryPreparePatch(modifiedZip, Path.Combine(work, "stg_modified"), new Version(3, 1, 3), new Version(3, 2, 0), out var modifiedPrepared, out var modifiedError),
            "Modified-source fixture must prepare: " + modifiedError);
        File.WriteAllText(Path.Combine(modifiedPrepared!.StagingDirectory, "a.txt"), "tampered-after-prepare");
        var modifiedRun = RunApplyForTest(work, modifiedPrepared, install);
        Assert(modifiedRun.Code == 1, $"Modified staged source must fail (exit {modifiedRun.Code}): {modifiedRun.Log}");
        Assert(modifiedRun.Log.Contains("Source hash mismatch", StringComparison.Ordinal), "Modified source hash must be detected: " + modifiedRun.Log);
        Assert(File.ReadAllText(Path.Combine(install, "a.txt")) == "old-a", "Modified source must not overwrite target");

        var unsafePatch = new PreparedPatch { StagingDirectory = Path.Combine(work, "stg_missing"), Files = ["../evil.txt"], TargetVersion = "3.2.0", BaseVersion = "3.1.3" };
        Assert(!DeltaUpdateService.TryValidateApplyTarget(unsafePatch, install, out var unsafeError), "Parent traversal target must be rejected");
        Assert(unsafeError.Contains("unsafe", StringComparison.OrdinalIgnoreCase), "Unsafe target error expected: " + unsafeError);
        var escaped = false;
        try { DeltaUpdateService.BuildApplyScript(unsafePatch, install, 0, Path.Combine(work, "unsafe.log"), waitForProcess: false, relaunch: false); }
        catch (ArgumentException) { escaped = true; }
        Assert(escaped, "BuildApplyScript must throw on unsafe target paths");
        Assert(!File.Exists(Path.Combine(work, "evil.txt")), "Nothing may be written outside the install directory");

        var absolutePatch = new PreparedPatch { StagingDirectory = Path.Combine(work, "stg_missing"), RemovedFiles = ["C:\\Windows\\evil.txt"], TargetVersion = "3.2.0", BaseVersion = "3.1.3" };
        Assert(!DeltaUpdateService.TryValidateApplyTarget(absolutePatch, install, out _), "Absolute target path must be rejected");
        Assert(!DeltaUpdateService.TryValidateApplyTarget(unsafePatch, Path.Combine(work, "no-such-install"), out _), "Missing install directory must be rejected");
    });

    Check("DeltaUpdateService rolls back overwritten and newly added files when a target file is locked", () =>
    {
        var work = Path.Combine(tempRoot, "apply_locked");
        var install = Path.Combine(work, "install");
        Directory.CreateDirectory(install);
        File.WriteAllText(Path.Combine(install, "a.txt"), "old-a");
        File.WriteAllText(Path.Combine(install, "locked.dll"), "old-locked");
        File.WriteAllText(Path.Combine(install, "user.txt"), "keep-me");
        var zip = BuildPatchZipForTest(work, "locked.zip", "3.1.3", "3.2.0",
            [("a.txt", "new-a"), ("new.txt", "new-file"), ("locked.dll", "new-locked")]);
        Assert(DeltaUpdateService.TryPreparePatch(zip, Path.Combine(work, "staging"), new Version(3, 1, 3), new Version(3, 2, 0), out var prepared, out var error),
            "Locked fixture must prepare: " + error);

        int code;
        string log;
        using (var lockStream = new FileStream(Path.Combine(install, "locked.dll"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            (code, log) = RunApplyForTest(work, prepared!, install, retryCount: 1, retryDelayMs: 10);
        }
        Assert(code == 1, $"Locked target must fail with rollback (exit {code}): {log}");
        Assert(log.Contains("ROLLED BACK", StringComparison.Ordinal), "Locked target must log rollback: " + log);
        Assert(File.ReadAllText(Path.Combine(install, "a.txt")) == "old-a", "Overwritten file must be restored");
        Assert(File.ReadAllText(Path.Combine(install, "locked.dll")) == "old-locked", "Locked file must keep original content");
        Assert(!File.Exists(Path.Combine(install, "new.txt")), "Newly added file must be removed during rollback");
        Assert(File.ReadAllText(Path.Combine(install, "user.txt")) == "keep-me", "User file must remain untouched");
        Assert(!File.Exists(Path.Combine(install, DeltaUpdateService.MarkerFileName)), "Failed apply must not write marker");
    });

    Check("DeltaUpdateService restores removed files during rollback and excludes concurrent apply via mutex", () =>
    {
        var work = Path.Combine(tempRoot, "apply_remove");
        var install = Path.Combine(work, "install");
        Directory.CreateDirectory(install);
        File.WriteAllText(Path.Combine(install, "a.txt"), "old-a");
        File.WriteAllText(Path.Combine(install, "obsolete.txt"), "old-obsolete");
        File.WriteAllText(Path.Combine(install, "locked-remove.txt"), "old-locked-remove");
        var zip = BuildPatchZipForTest(work, "remove.zip", "3.1.3", "3.2.0",
            [("a.txt", "new-a")], ["obsolete.txt", "locked-remove.txt"]);
        Assert(DeltaUpdateService.TryPreparePatch(zip, Path.Combine(work, "staging"), new Version(3, 1, 3), new Version(3, 2, 0), out var prepared, out var error),
            "Remove fixture must prepare: " + error);

        int code;
        string log;
        using (var lockStream = new FileStream(Path.Combine(install, "locked-remove.txt"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            (code, log) = RunApplyForTest(work, prepared!, install, retryCount: 1, retryDelayMs: 10);
        }
        Assert(code == 1, $"Locked remove must fail (exit {code}): {log}");
        Assert(log.Contains("ROLLED BACK", StringComparison.Ordinal), "Locked remove must roll back: " + log);
        Assert(File.ReadAllText(Path.Combine(install, "a.txt")) == "old-a", "Changed file must be restored after remove failure");
        Assert(File.Exists(Path.Combine(install, "obsolete.txt")) && File.ReadAllText(Path.Combine(install, "obsolete.txt")) == "old-obsolete",
            "Removed file must be restored during rollback");
        Assert(File.Exists(Path.Combine(install, "locked-remove.txt")), "Locked remove file must still exist");

        var work2 = Path.Combine(tempRoot, "apply_mutex");
        var install2 = Path.Combine(work2, "install");
        Directory.CreateDirectory(install2);
        File.WriteAllText(Path.Combine(install2, "a.txt"), "old-a");
        var zip2 = BuildPatchZipForTest(work2, "mutex.zip", "3.1.3", "3.2.0", [("a.txt", "new-a")]);
        Assert(DeltaUpdateService.TryPreparePatch(zip2, Path.Combine(work2, "staging"), new Version(3, 1, 3), new Version(3, 2, 0), out var prepared2, out var error2),
            "Mutex fixture must prepare: " + error2);

        var mutex = new Mutex(true, DeltaUpdateService.ApplyMutexName, out var createdNew);
        var released = false;
        try
        {
            Assert(createdNew, "Test could not acquire apply mutex");
            var busy = RunApplyForTest(work2, prepared2!, install2);
            Assert(busy.Code == 3, $"Concurrent apply must exit 3 (exit {busy.Code}): {busy.Log}");
            Assert(busy.Log.Contains("ANOTHER UPDATE IS ALREADY RUNNING", StringComparison.Ordinal), "Concurrent apply must be logged: " + busy.Log);
            Assert(File.ReadAllText(Path.Combine(install2, "a.txt")) == "old-a", "Concurrent apply must not touch files");
            mutex.ReleaseMutex();
            released = true;
            var free = RunApplyForTest(work2, prepared2!, install2);
            Assert(free.Code == 0, $"Apply after mutex release must succeed (exit {free.Code}): {free.Log}");
            Assert(File.ReadAllText(Path.Combine(install2, "a.txt")) == "new-a", "Apply after mutex release must update files");
        }
        finally
        {
            if (!released)
            {
                try { mutex.ReleaseMutex(); } catch { }
            }
            mutex.Dispose();
        }
    });

    Check("make-patch.ps1 generates patches for three bases and UpdateService selects the matching base", () =>
    {
        var repoRoot = FindRepoRoot();
        var makePatch = Path.Combine(repoRoot, "scripts", "make-patch.ps1");
        var work = Path.Combine(tempRoot, "multibase");
        var newPayload = Path.Combine(work, "new-payload");
        Directory.CreateDirectory(Path.Combine(newPayload, "Assets"));
        File.WriteAllText(Path.Combine(newPayload, "Assets", "app.txt"), "new-app");
        File.WriteAllText(Path.Combine(newPayload, "NitroTac.exe"), "new-exe");

        var bases = new[] { "3.1.1", "3.1.2", "3.1.3" };
        var specs = new List<string>();
        foreach (var baseVersion in bases)
        {
            var oldPayload = Path.Combine(work, "base-" + baseVersion);
            Directory.CreateDirectory(Path.Combine(oldPayload, "Assets"));
            File.WriteAllText(Path.Combine(oldPayload, "Assets", "app.txt"), "old-app-" + baseVersion);
            File.WriteAllText(Path.Combine(oldPayload, "NitroTac.exe"), "old-exe-" + baseVersion);
            File.WriteAllText(Path.Combine(oldPayload, "legacy.dll"), "old-legacy-" + baseVersion);
            var outZip = Path.Combine(work, $"NITRO_TAC_{baseVersion}_to_3.2.0_patch.zip");
            specs.Add($"{baseVersion}|{oldPayload}|{outZip}");
        }
        var runner = Path.Combine(work, "run-make-patch.ps1");
        var baseArray = string.Join(", ", specs.Select(s => "'" + s.Replace("'", "''") + "'"));
        File.WriteAllText(runner,
            $"& '{makePatch.Replace("'", "''")}' -NewPayload '{newPayload}' -Version '3.2.0' -BasePayloads @({baseArray})",
            new UTF8Encoding(false));
        var run = RunProcess(PowerShellExe(), $"-NoProfile -ExecutionPolicy Bypass -File \"{runner}\"", 60000);
        Assert(run.Code == 0, $"make-patch.ps1 multi-base failed (exit {run.Code}): {run.Output}");

        var patchAssets = new List<object>();
        foreach (var baseVersion in bases)
        {
            var zip = Path.Combine(work, $"NITRO_TAC_{baseVersion}_to_3.2.0_patch.zip");
            Assert(File.Exists(zip), "Missing patch for base " + baseVersion);
            Assert(DeltaUpdateService.TryPreparePatch(zip, Path.Combine(work, "stg-" + baseVersion), Version.Parse(baseVersion), new Version(3, 2, 0), out var prepared, out var error),
                $"Patch for {baseVersion} must validate: {error}");
            Assert(prepared!.BaseVersion == baseVersion && prepared.TargetVersion == "3.2.0", "Patch version metadata mismatch");
            Assert(prepared.RemovedFiles.Contains("legacy.dll"), "Removed file must be listed in multi-base patch");
            var wrongBase = bases.First(b => b != baseVersion);
            Assert(!DeltaUpdateService.TryPreparePatch(zip, Path.Combine(work, "stg-wrong-" + baseVersion), Version.Parse(wrongBase), new Version(3, 2, 0), out _, out _),
                $"Patch for {baseVersion} must be rejected for base {wrongBase}");
            patchAssets.Add(new
            {
                name = Path.GetFileName(zip),
                browser_download_url = "https://example.test/" + Path.GetFileName(zip),
                size = new FileInfo(zip).Length
            });
        }

        var assets = new List<object>
        {
            new { name = "NITRO_TAC_3.2.0_Setup.exe", browser_download_url = "https://example.test/setup.exe", size = 123456 },
            new { name = "SHA256SUMS.txt", browser_download_url = "https://example.test/SHA256SUMS.txt", size = 200 }
        };
        assets.AddRange(patchAssets);
        var releaseJson = JsonSerializer.Serialize(new
        {
            tag_name = "v3.2.0",
            name = "NITRO TAC 3.2.0",
            body = "notes",
            html_url = "https://example.test/release",
            published_at = "2026-12-24T00:00:00Z",
            draft = false,
            prerelease = false,
            assets
        });
        var check = UpdateService.EvaluateLatest(releaseJson, new Version(3, 1, 2));
        Assert(check.Success && check.UpdateAvailable && check.Release != null, "Release with three patches must parse");
        Assert(check.Release!.Patches.Count == 3, "All three patch assets must be parsed");
        foreach (var baseVersion in bases)
        {
            var match = check.Release.FindPatchFor(Version.Parse(baseVersion));
            Assert(match != null && match.Asset.Name == $"NITRO_TAC_{baseVersion}_to_3.2.0_patch.zip", "App did not select the patch for base " + baseVersion);
        }
        Assert(check.Release.FindPatchFor(new Version(3, 1, 0)) == null, "Unknown base version must not select a patch");
    });

    Check("MusicSettings clamps volume, steps by 10 percent and enables playback by default", () =>
    {
        var defaults = new AppSettings();
        Assert(defaults.MusicPlaybackEnabled, "Music playback must default to enabled");
        Assert(defaults.MusicVolume == MusicSettings.DefaultVolume, "Default music volume mismatch");
        Assert(MusicSettings.ClampVolume(-0.5) == 0.0, "Negative volume must clamp to 0");
        Assert(MusicSettings.ClampVolume(1.5) == 1.0, "Volume above 1 must clamp to 1");
        Assert(MusicSettings.ClampVolume(double.NaN) == MusicSettings.DefaultVolume, "NaN volume must fall back to default");
        Assert(MusicSettings.ClampVolume(double.PositiveInfinity) == MusicSettings.DefaultVolume, "Infinite volume must fall back to default");
        Assert(MusicSettings.StepVolume(0.45, -1) == 0.35, "Volume down step mismatch");
        Assert(MusicSettings.StepVolume(0.45, 1) == 0.55, "Volume up step mismatch");
        Assert(MusicSettings.StepVolume(0.05, -1) == 0.0, "Volume down must clamp at 0");
        Assert(MusicSettings.StepVolume(0.95, 1) == 1.0, "Volume up must clamp at 1");
        Assert(MusicSettings.Percent(0.45) == 45 && MusicSettings.Percent(2.0) == 100, "Volume percent conversion mismatch");
    });

    Check("BoundedDoubleHistory keeps newest values in order and is thread-safe", () =>
    {
        var h = new BoundedDoubleHistory(3);
        h.Add(1); h.Add(2); h.Add(3);
        Assert(h.Count == 3 && h[0] == 1 && h[2] == 3, "Initial ring contents wrong");
        h.Add(4);
        Assert(h.Count == 3 && h.ToArray().SequenceEqual(new double[] { 2, 3, 4 }), "Ring must overwrite the oldest sample");
        System.Collections.IEnumerable nonGeneric = h;
        int count = 0;
        foreach (var _ in nonGeneric) count++;
        Assert(count == 3, "Non-generic IEnumerable must enumerate the current ring");
        h.Clear();
        Assert(h.Count == 0 && h.ToArray().Length == 0, "Clear must empty the ring");

        var parallel = new BoundedDoubleHistory(60);
        Parallel.For(0, 500, i => parallel.Add(i));
        Assert(parallel.Count == 60 && parallel.ToArray().Length == 60, "Concurrent adds must stay bounded");
    });

    Check("GameLoopConfigsDbService pre-flight schema gate accepts real layout and rejects unknown ones", () =>
    {
        var missingCore = Path.Combine(tempRoot, "schema-missing-core.db");
        using (var conn = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={missingCore}"))
        {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "CREATE TABLE unrelated (id INTEGER PRIMARY KEY);";
            cmd.ExecuteNonQuery();
        }
        var r1 = new GameLoopConfigsDbService(missingCore).PreflightSchemaCheck();
        Assert(!r1.Ok && r1.Error.Contains("configs", StringComparison.OrdinalIgnoreCase), "Missing configs table must be refused");

        var noValue = Path.Combine(tempRoot, "schema-no-value.db");
        using (var conn = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={noValue}"))
        {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "CREATE TABLE configs (id INTEGER PRIMARY KEY, key TEXT);";
            cmd.ExecuteNonQuery();
        }
        var r2 = new GameLoopConfigsDbService(noValue).PreflightSchemaCheck();
        Assert(!r2.Ok && r2.Error.Contains("value", StringComparison.OrdinalIgnoreCase), "configs without value column must be refused");

        var configsOnly = Path.Combine(tempRoot, "schema-configs-only.db");
        using (var conn = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={configsOnly}"))
        {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "CREATE TABLE configs (id INTEGER PRIMARY KEY, key TEXT, value TEXT, encrypt INTEGER, json_data TEXT);";
            cmd.ExecuteNonQuery();
        }
        var okCore = new GameLoopConfigsDbService(configsOnly).PreflightSchemaCheck();
        Assert(okCore.Ok && okCore.TableCount >= 1, "Valid core schema must pass: " + okCore.Error);
        var missingKeymap = new GameLoopConfigsDbService(configsOnly).PreflightSchemaCheck(requireKeymapTables: true);
        Assert(!missingKeymap.Ok && missingKeymap.Error.Contains("key_map", StringComparison.OrdinalIgnoreCase), "Keymap pre-flight must require key_map tables");

        var fullDb = CreateKeymapTestDb(Path.Combine(tempRoot, "schema-full.db"));
        var full = new GameLoopConfigsDbService(fullDb).PreflightSchemaCheck(requireKeymapTables: true);
        Assert(full.Ok, "Full GameLoop layout must pass keymap pre-flight: " + full.Error);
    });

    Check("GameLoopConfigsDbService rotates safety backups, prunes to newest three and keeps unrelated files", () =>
    {
        var dir = Path.Combine(tempRoot, "rotating-backups");
        Directory.CreateDirectory(dir);
        var db = Path.Combine(dir, "Configs.db");
        using (var conn = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={db}"))
        {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "CREATE TABLE configs (id INTEGER PRIMARY KEY, key TEXT, value TEXT, encrypt INTEGER, json_data TEXT);";
            cmd.ExecuteNonQuery();
            cmd.CommandText = "INSERT INTO configs (key, value, encrypt, json_data) VALUES ('androws.com.tencent.ig.local_user_config', '{}', 0, '');";
            cmd.ExecuteNonQuery();
        }
        var svc = new GameLoopConfigsDbService(db);
        var disp = new DisplayProfile { Width = 1920, Height = 1080, MatchFps = 60, Quality = GraphicsQuality.HD };
        Assert(svc.ApplyDisplaySettings(disp, out var note), "Display apply failed: " + note);
        Assert(File.Exists(db + ".nitrotac.bak"), "Legacy safety backup must exist");
        Assert(Directory.GetFiles(dir, ".nitrotac.*.bak").Length >= 1, "Timestamped rotating backup must be created");

        foreach (var stamp in new[] { "000001", "000002", "000003", "000004", "000005" })
            File.WriteAllText(Path.Combine(dir, $".nitrotac.29990101_{stamp}.bak"), "snapshot-" + stamp);
        var unrelated = Path.Combine(dir, "unrelated.bak");
        File.WriteAllText(unrelated, "keep-me");

        GameLoopConfigsDbService.PruneRotatingBackups(db);
        var remaining = Directory.GetFiles(dir, ".nitrotac.*.bak")
            .Select(Path.GetFileName)
            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        Assert(remaining.Length == GameLoopConfigsDbService.RotatingBackupPoolSize, "Rotating pool must be capped at three");
        Assert(remaining.SequenceEqual(new[]
        {
            ".nitrotac.29990101_000003.bak",
            ".nitrotac.29990101_000004.bak",
            ".nitrotac.29990101_000005.bak"
        }), "Newest timestamped backups must survive: " + string.Join(",", remaining));
        Assert(File.Exists(unrelated) && File.Exists(db + ".nitrotac.bak"), "Unrelated .bak and legacy backup must not be pruned");
    });

    Check("GameLoopWriteGuard detects exclusive Configs.db and WAL locks", () =>
    {
        var dir = Path.Combine(tempRoot, "write-guard");
        Directory.CreateDirectory(dir);
        var db = Path.Combine(dir, "Configs.db");
        File.WriteAllBytes(db, new byte[] { 1, 2, 3 });
        Assert(!GameLoopWriteGuard.DbFilesLocked(db), "Unlocked database must not be reported locked");
        using (var hold = new FileStream(db, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Assert(GameLoopWriteGuard.DbFilesLocked(db), "Exclusively locked database must be detected");
        Assert(!GameLoopWriteGuard.DbFilesLocked(db), "Database must be reported clean after the lock is released");

        var wal = db + "-wal";
        File.WriteAllBytes(wal, new byte[] { 4 });
        using (var hold = new FileStream(wal, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Assert(GameLoopWriteGuard.DbFilesLocked(db), "Exclusively locked WAL must be detected");
    });

    Check("DiagnosticLogger keeps a bounded ring and writes to the requested directory", () =>
    {
        DiagnosticLogger.Clear();
        try
        {
            var logDir = Path.Combine(tempRoot, "diagnostic-log");
            var total = DiagnosticLogger.RingCapacity + 25;
            for (int i = 0; i < total; i++)
                DiagnosticLogger.Log("TestArea", $"event-{i}", logDir);
            var recent = DiagnosticLogger.Recent(500);
            Assert(recent.Count == DiagnosticLogger.RingCapacity, "Diagnostic ring must stay bounded");
            Assert(recent[0].Message == $"event-{total - 1}", "Recent() must return newest events first");
            var logPath = DiagnosticLogger.LogPath(logDir);
            Assert(File.Exists(logPath) && new FileInfo(logPath).Length > 0, "Diagnostics log file missing");
            var report = DiagnosticLogger.FormatForReport(10);
            Assert(report.Contains("TestArea", StringComparison.Ordinal) && report.Contains("event-", StringComparison.Ordinal), "Report missing diagnostic events");
            Assert(DiagnosticLogger.LogPath(Path.Combine(tempRoot, "other-dir")) != logPath, "LogPath must honor the provided directory");
        }
        finally
        {
            DiagnosticLogger.Clear();
        }
    });

    Check("GameLoopDetector flags TAC/GLABox folders and tolerates unversioned stubs", () =>
    {
        var tacDir = Path.Combine(tempRoot, "FakeTac", "Application", "7.0.19.11");
        Directory.CreateDirectory(tacDir);
        File.WriteAllText(Path.Combine(tacDir, "GameLoopEmulator.exe"), "stub");
        File.WriteAllText(Path.Combine(tacDir, "GLABoxHeadless.exe"), "stub");
        var tac = new GameLoopDetector().Detect(tacDir);
        Assert(tac.Detected && tac.IsTacGlaBoxFamily, "Folder with GLABoxHeadless.exe must be flagged as TAC family");
        Assert(tac.Version == null, "Unversioned stub must report a null version without throwing");

        var plainDir = Path.Combine(tempRoot, "FakePlain");
        Directory.CreateDirectory(plainDir);
        File.WriteAllText(Path.Combine(plainDir, "GameLoopEmulator.exe"), "stub");
        var plain = new GameLoopDetector().Detect(plainDir);
        Assert(plain.Detected && !plain.IsTacGlaBoxFamily, "Plain GameLoop folder must not be flagged as TAC family");
    });

    Check("GameLoopKeymapImportService refuses unknown schema before creating a backup or writing", () =>
    {
        var db = Path.Combine(tempRoot, "import-unknown-schema.db");
        using (var conn = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={db}"))
        {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "CREATE TABLE configs (id INTEGER PRIMARY KEY, key TEXT, value TEXT, encrypt INTEGER, json_data TEXT);";
            cmd.ExecuteNonQuery();
        }
        var file = Path.Combine(tempRoot, "unknown-schema-ready.xml");
        File.WriteAllText(file,
            "<KeyMapFileData><Screenshot><RawData>AQIDBA==</RawData></Screenshot>" +
            "<KeyMapSolution SolutionID=\"909090\" SolutionName=\"Blocked Layout\"><Key/></KeyMapSolution></KeyMapFileData>");
        var res = GameLoopKeymapImportService.ImportReadyKeymap(file, db);
        Assert(!res.Success && res.Message.Contains("key_map", StringComparison.OrdinalIgnoreCase), "Unknown keymap schema must be refused: " + res.Message);
        Assert(!File.Exists(db + ".nitrotac.bak"), "Refused import must not create a backup or modify the database");
    });

    Check("GameLoopAdbService discovery always includes verified/legacy ports without duplicates", () =>
    {
        var ports = GameLoopAdbService.DiscoverLoopbackPorts(null);
        Assert(ports.Length <= 64, "Port discovery must stay bounded");
        Assert(ports.Distinct().Count() == ports.Length, "Discovered ports must be unique");
        foreach (var expected in new[] { 5555, 21503, 21505, 21507 })
            Assert(ports.Contains(expected), $"Verified/legacy port {expected} must remain in the candidate set");
    });

    Check("VersionUpdatesService parses documented release categories without inventing details", () =>
    {
        var body = """
# NITRO TAC 3.3.42

## Summary

Version 3.3.42 updates the scrollbar theme and adds the Version Updates page.

## What's New

- Added centralized scrollbar styles.
- Added the Version Updates window.

## Bug Fixes

- Fixed a binding issue in a release-history card.

## Security

No security changes documented.
""";
        var details = VersionUpdatesService.ParseDetails(body);
        Assert(details.NewFeatures.Count == 2, "What's New bullets must parse into New Features");
        Assert(details.BugFixes.Count == 1, "Bug Fixes bullets must parse correctly");
        Assert(details.Security.Count == 0, "A no-change notice must not appear as a security update");
        Assert(details.Improvements.Count == 0 && details.Performance.Count == 0,
            "Unmentioned improvements/performance must remain unpopulated");
        Assert(VersionUpdatesService.ParseDetails("").NewFeatures.Count == 0,
            "Missing release notes must not invent features");
        Assert(!VersionUpdatesService.HasDocumentedContent("## Security\n\nNo security changes documented."),
            "Releases containing only no-change notices must be omitted from history");
    });

    Check("VersionUpdatesService selects Arabic and English release notes independently", () =>
    {
        var body = """
# NITRO TAC 3.3.42

## العربية

### الملخص

ملخص عربي موثق.

### ما الجديد في هذا التحديث؟

- ميزة عربية موثقة.

### إصلاحات الأخطاء

- إصلاح عربي موثق.

## English

### Summary

Documented English summary.

### What's new in this release?

- Documented English feature.

### Bug Fixes

- Documented English fix.
""";
        var arabic = VersionUpdatesService.ParseDetails(body, isRtl: true);
        var english = VersionUpdatesService.ParseDetails(body, isRtl: false);
        Assert(arabic.NewFeatures.SequenceEqual(new[] { "ميزة عربية موثقة." }),
            "Arabic feature details must be selected for Arabic UI");
        Assert(arabic.BugFixes.SequenceEqual(new[] { "إصلاح عربي موثق." }),
            "Arabic fix details must be selected for Arabic UI");
        Assert(english.NewFeatures.SequenceEqual(new[] { "Documented English feature." }),
            "English feature details must be selected for English UI");
        Assert(english.BugFixes.SequenceEqual(new[] { "Documented English fix." }),
            "English fix details must be selected for English UI");
        Assert(VersionUpdatesService.ExtractSummary(body, isRtl: true) == "ملخص عربي موثق.",
            "Arabic summary must be selected for Arabic UI");
        Assert(VersionUpdatesService.ExtractSummary(body, isRtl: false) == "Documented English summary.",
            "English summary must be selected for English UI");
        Assert(VersionUpdatesService.HasDocumentedContent(body),
            "A release with documented bilingual details must remain in history");
    });

    Check("Published-version release notes contain useful explanations in both languages", () =>
    {
        var root = new DirectoryInfo(Environment.CurrentDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "NITRO_TAC.slnx")))
            root = root.Parent;
        Assert(root != null, "Repository root could not be located for release-note checks");

        var versions = new[]
        {
            "v3.3.42.md", "v3.3.41.md", "v3.3.3.md", "v3.3.2.md", "v3.3.1.md",
            "v3.3.0.md", "v3.2.0.md", "v3.1.3.md", "v3.1.2.md"
        };
        foreach (var version in versions)
        {
            var path = Path.Combine(root!.FullName, "docs", "release-notes", version);
            Assert(File.Exists(path), $"Release notes are missing for {version}");
            var body = File.ReadAllText(path);
            foreach (var isRtl in new[] { false, true })
            {
                var summary = VersionUpdatesService.ExtractSummary(body, isRtl);
                var details = VersionUpdatesService.ParseDetails(body, isRtl);
                var count = details.NewFeatures.Count + details.Improvements.Count +
                            details.BugFixes.Count + details.Security.Count + details.Performance.Count;
                Assert(!string.IsNullOrWhiteSpace(summary) || count > 0,
                    $"{version} must explain its changes in {(isRtl ? "Arabic" : "English")}");
            }
        }
    });
}
finally
{
    try { Directory.Delete(tempRoot, recursive: true); } catch { }
}

Console.WriteLine($"\nTotal: {passed} passed, {failed} failed.");

if (args.Contains("--live-adb"))
{
    Console.WriteLine("\n=== LIVE ADB (opt-in, affects the running GameLoop emulator) ===");
    var appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NITRO_TAC");
    var liveStore = new JsonStore(appData);
    var install = new GameLoopDetector().Detect(null);
    var svc = new PubgInGameGraphicsService(liveStore, install);
    try
    {
        var probe = svc.Probe();
        Console.WriteLine($"PROBE found={probe.AdbFound} online={probe.DeviceOnline} version={probe.PubgVersion} save={probe.SavePath} read={probe.ReadAccess} write={probe.WriteAccess} root={probe.RootAvailable} note={probe.Note}");
        var read = svc.Read();
        Console.WriteLine($"READ ok={read.Ok}: {read.Message}");
        if (args.Contains("--apply"))
        {
            var res = svc.Apply(new PubgInGameApplyRequest(6, 8, ClearAutoAdapt: true, LaunchAfter: true, WaitForGameAfterLaunch: true), p => Console.WriteLine("[progress] " + p));
            Console.WriteLine($"APPLY success={res.Success} changed={res.Changed} readback={res.VerifiedReadback} afterLaunch={res.VerifiedAfterLaunch} menuConfirmed={res.InGameMenuConfirmed} backup={res.BackupPath}");
            Console.WriteLine(res.Summary);
            Console.WriteLine(res.Log);
        }
        if (args.Contains("--undo"))
        {
            var undo = svc.UndoLast(p => Console.WriteLine("[progress] " + p));
            Console.WriteLine($"UNDO success={undo.Success}: {undo.Summary}");
            Console.WriteLine(undo.Log);
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine("LIVE ERROR: " + ex);
    }
}

return failed == 0 ? 0 : 1;
