using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using NitroTac.Core.Models;

namespace NitroTac.Core.Services;

public sealed class GameLoopConfigsDbService
{
    public const string PubgProfileKey = "gameloop.game_display.profile.pubgm_global";
    public const string PubgLocalConfigKey = "androws.com.tencent.ig.local_user_config";

    /// <summary>Core table that must exist for any display write (MEDIUM-02 pre-flight schema gate).</summary>
    public const string CoreTableConfigs = "configs";
    /// <summary>Tables required only for smart-keymap activation.</summary>
    public const string KeymapTableOfficial = "key_map_configs_cache_official";
    public const string KeymapTableAux = "key_map_aux_setting";

    /// <summary>WAL checkpoint + busy timeout so a concurrent GameLoop writer is detected, not raced.</summary>
    private const int ConnectionBusyTimeoutSeconds = 15;

    /// <summary>Number of timestamped rotating safety backups kept next to Configs.db (LOW-03).</summary>
    public const int RotatingBackupPoolSize = 3;
    private const string RotatingBackupPrefix = ".nitrotac.";
    private const string RotatingBackupSuffix = ".bak";

    public static string DefaultDbPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Tencent", "GameLoop", "db", "Configs.db");

    private readonly string _dbPath;

    public GameLoopConfigsDbService(string? dbPathOverride = null)
    {
        _dbPath = dbPathOverride ?? DefaultDbPath;
    }

    public bool Exists => File.Exists(_dbPath);

    /// <summary>
    /// Pre-flight schema validation (MEDIUM-02): the core "configs" table with a writable "value"
    /// column must exist; keymap operations additionally need the two key_map tables. Missing core
    /// schema means an unknown GameLoop generation: the write is refused with an explicit diagnostic
    /// instead of a generic exception, and GameLoop's own triggers/extra tables are tolerated.
    /// </summary>
    public PreflightResult PreflightSchemaCheck(bool requireKeymapTables = false)
    {
        if (!Exists)
            return PreflightResult.Fail("Configs.db not found.");
        try
        {
            using var conn = OpenReadOnlyConnection();
            var tables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT name FROM sqlite_master WHERE type IN ('table','trigger')";
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                    tables.Add(reader.GetString(0));
            }
            if (!tables.Contains(CoreTableConfigs))
                return PreflightResult.Fail(
                    "Configs.db schema is missing the core 'configs' table (unknown GameLoop generation) — write refused.");
            if (requireKeymapTables && (!tables.Contains(KeymapTableOfficial) || !tables.Contains(KeymapTableAux)))
                return PreflightResult.Fail(
                    "Configs.db is missing key_map tables — smart keymap activation not available for this GameLoop build.");

            // The core table must expose the JSON payload column we upsert.
            using var info = conn.CreateCommand();
            info.CommandText = $"PRAGMA table_info({CoreTableConfigs})";
            bool hasValue = false;
            using (var reader = info.ExecuteReader())
            {
                while (reader.Read())
                {
                    if (string.Equals(reader.GetString(1), "value", StringComparison.OrdinalIgnoreCase))
                    {
                        hasValue = true;
                        break;
                    }
                }
            }
            if (!hasValue)
                return PreflightResult.Fail(
                    "Configs.db 'configs' table has no 'value' column — unknown GameLoop schema, write refused.");
            return PreflightResult.Success(tables.Count);
        }
        catch (Exception ex)
        {
            return PreflightResult.Fail($"Schema pre-flight check failed: {ex.Message}");
        }
    }

    public sealed record PreflightResult(bool Ok, string Error, int TableCount)
    {
        internal static PreflightResult Success(int tables) => new(true, string.Empty, tables);
        internal static PreflightResult Fail(string error) => new(false, error, 0);
    }

    /// <summary>
    /// Updates GameLoop 7.x Configs.db selectively (only when values differ),
    /// preserves original keymapping tables/settings untouched, and verifies written values.
    /// Target render size comes from the explicit Quality gear (4K/2K/…) or base resolution,
    /// adapted to the Window aspect via <paramref name="canvasAspect"/> (or profile.IpadViewMode),
    /// and is written explicitly to resolution/landscape_size/landscape_render_wnd_size so the
    /// emulator creates a virtual display of that size regardless of the Windows desktop size.
    /// Aspect is only written when <paramref name="applyAspect"/> is true.
    /// </summary>
    public bool ApplyDisplaySettings(DisplayProfile profile, out string statusNote, bool applyAspect = true, double? canvasAspect = null)
        => ApplyDisplaySettings(profile, out statusNote, applyAspect, canvasAspect, enforceWriteGate: false);

    /// <summary>
    /// Same as <see cref="ApplyDisplaySettings(DisplayProfile, out string, bool, double?)"/> but when
    /// <paramref name="enforceWriteGate"/> is set it first runs the atomic process + WAL lock gate
    /// (GameLoopWriteGuard) and the pre-flight schema check, refusing to write when GameLoop is still
    /// live or the schema is unknown. This is the 7.0.19.x / TAC overwrite protection: the TAC backend
    /// (GLABoxHeadless/QMEmulatorService) must be fully closed before Configs.db is written, or it will
    /// flush stale values back over this write via Configs.db-wal seconds later.
    /// </summary>
    public bool ApplyDisplaySettings(
        DisplayProfile profile,
        out string statusNote,
        bool applyAspect,
        double? canvasAspect,
        bool enforceWriteGate)
    {
        if (!Exists)
        {
            statusNote = "GameLoop Configs.db not found (saved locally only).";
            return false;
        }

        if (enforceWriteGate)
        {
            var gate = GameLoopWriteGuard.EnsureReadyForDbWrite(_dbPath, closeIfRunning: true);
            if (!gate.Ready)
            {
                statusNote = gate.Note;
                DiagnosticLogger.Log("Configs.db", "Write gate blocked: " + statusNote);
                return false;
            }
        }

        var schema = PreflightSchemaCheck();
        if (!schema.Ok)
        {
            statusNote = schema.Error + " Update GameLoop or verify the installation, then retry.";
            DiagnosticLogger.Log("Configs.db", "Schema gate blocked: " + schema.Error);
            return false;
        }

        try
        {
            // Hoist the write targets so they can be re-verified on an independent read-only connection
            // after the writer is disposed.
            int targetClarity, targetWidth, targetHeight, targetAspect, pubgResolution;
            bool userSelectAspect;
            int? renderQuality;
            bool anyUpdated = false;
            var width = profile.Width;
            var height = profile.Height;

            using (var conn = OpenConnection())
            {
                // Fold any existing WAL first, then snapshot the consistent main database before writing.
                Checkpoint(conn);
                SnapshotSafetyBackup();
                using var tx = conn.BeginTransaction();

                targetClarity = GameLoopDisplayMapping.ClarityForProfile(profile.ClarityGear, width, height);
                var aspect = canvasAspect ?? GameLoopDisplayMapping.AspectRatioFor(profile.IpadViewMode);
                (targetWidth, targetHeight) = GameLoopDisplayMapping.TargetDimensions(profile.ClarityGear, width, height, aspect);
                (targetAspect, userSelectAspect) = GameLoopDisplayMapping.AspectFor(profile.IpadViewMode);
                renderQuality = GameLoopDisplayMapping.PubgRenderQuality(profile.Quality);
                pubgResolution = GameLoopDisplayMapping.PubgResolutionFor(targetWidth, targetHeight);

            // 1. Update per-game local_user_config for PUBG Mobile (com.tencent.ig)
            var raw = ReadConfigValue(conn, PubgLocalConfigKey);
            var root = string.IsNullOrWhiteSpace(raw)
                ? new JsonObject()
                : JsonNode.Parse(raw)?.AsObject() ?? new JsonObject();
            bool localChanged = false;

            // Explicit positive resolution selects GameLoop's custom-resolution path, which creates
            // the virtual display at exactly this size even when the desktop is smaller (verified in
            // GameLoop logs: resolution [2560,1440] -> virtual display 2560×1440 on a 1440×1080 desktop).
            SetProp(root, "landscape_render_wnd_size", new JsonArray(targetWidth, targetHeight), ref localChanged);
            SetProp(root, "resolution", new JsonArray(targetWidth, targetHeight), ref localChanged);
            SetProp(root, "landscape_size", new JsonArray(targetWidth, targetHeight), ref localChanged);
            SetProp(root, "frame_rate", profile.MatchFps, ref localChanged);
            SetProp(root, "low_latency_mode", true, ref localChanged);
            if (applyAspect)
            {
                SetProp(root, "aspect_ratio", targetAspect, ref localChanged);
                SetProp(root, "user_select_aspect_ratio", userSelectAspect, ref localChanged);
            }
            SetProp(root, "clarity", targetClarity, ref localChanged);
            SetProp(root, "user_select_clarity", true, ref localChanged);

            if (localChanged)
            {
                WriteConfigValue(conn, PubgLocalConfigKey, root.ToJsonString(), tx);
                anyUpdated = true;
            }

            // 2. Update host_config default_frame_rate (and lift maximum_frame_rate if below target)
            var hostRaw = ReadConfigValue(conn, "androws.com.tencent.androws.host_config");
            if (!string.IsNullOrWhiteSpace(hostRaw))
            {
                var hostObj = JsonNode.Parse(hostRaw)?.AsObject();
                if (hostObj != null)
                {
                    bool hostChanged = false;
                    SetProp(hostObj, "default_frame_rate", profile.MatchFps, ref hostChanged);
                    var maxNode = hostObj["maximum_frame_rate"];
                    if (maxNode is JsonValue maxVal && maxVal.TryGetValue<int>(out var maxFps) && maxFps < profile.MatchFps)
                    {
                        SetProp(hostObj, "maximum_frame_rate", profile.MatchFps, ref hostChanged);
                    }
                    if (hostChanged)
                    {
                        WriteConfigValue(conn, "androws.com.tencent.androws.host_config", hostObj.ToJsonString(), tx);
                        anyUpdated = true;
                    }
                }
            }

            // 3. Ensure keymapping sidebar & in-game keybinding visibility stay intact (never delete bindings)
            var igHostRaw = ReadConfigValue(conn, "androws.com.tencent.ig.host_config");
            if (!string.IsNullOrWhiteSpace(igHostRaw))
            {
                var igHost = JsonNode.Parse(igHostRaw)?.AsObject();
                var feat = igHost?["feature_config"]?.AsObject();
                if (feat != null && feat["is_show_keymap_sidebar"]?.GetValue<bool>() != true)
                {
                    feat["is_show_keymap_sidebar"] = true;
                    WriteConfigValue(conn, "androws.com.tencent.ig.host_config", igHost!.ToJsonString(), tx);
                    anyUpdated = true;
                }
            }

            // 4. GameLoop's own "Game settings -> PUBG MOBILE" profile (Graphics + Gaming Resolution)
            var pubgRaw = ReadConfigValue(conn, PubgProfileKey);
            JsonObject pubgObj;
            try
            {
                pubgObj = string.IsNullOrWhiteSpace(pubgRaw)
                    ? new JsonObject()
                    : JsonNode.Parse(pubgRaw)?.AsObject() ?? new JsonObject();
            }
            catch
            {
                pubgObj = new JsonObject();
            }

            var desiredPubg = new JsonObject
            {
                ["version"] = 1,
                ["resolution"] = pubgResolution
            };
            if (renderQuality.HasValue) desiredPubg["render_quality"] = renderQuality.Value;

            // Preserve unknown sibling fields from a future GameLoop version
            foreach (var pair in pubgObj)
            {
                if (pair.Key is "version" or "resolution" or "render_quality") continue;
                if (!desiredPubg.ContainsKey(pair.Key))
                    desiredPubg[pair.Key] = pair.Value?.DeepClone();
            }

            bool pubgChanged = pubgObj.Count == 0 || !JsonNode.DeepEquals(pubgObj, desiredPubg);
            if (pubgChanged)
            {
                WriteConfigValue(conn, PubgProfileKey, desiredPubg.ToJsonString(), tx);
                anyUpdated = true;
            }

            // Ensure key_map_aux_setting has tips=1 (keybindings visible)
            try
            {
                using var auxCmd = conn.CreateCommand();
                auxCmd.Transaction = tx;
                auxCmd.CommandText = "UPDATE key_map_aux_setting SET tips = 1 WHERE pkg_name = 'com.tencent.ig'";
                auxCmd.ExecuteNonQuery();
            }
            catch { }

            tx.Commit();

            // Truncate the WAL into the main file so a later GameLoop writer starts from our committed state.
            Checkpoint(conn);
            } // writer disposed: WAL truncated and handles released before independent verification

            // 5. Verify written values on an INDEPENDENT read-only connection (after the writer phase is
            //    closed) — parsing the JSON, never substring guesses.
            using var verifyConn = OpenReadOnlyConnection();
            var verifiedRaw = ReadConfigValue(verifyConn, PubgLocalConfigKey);
            var localVerified = VerifyLocalUserConfig(verifiedRaw, targetWidth, targetHeight,
                profile.MatchFps, targetClarity, targetAspect, userSelectAspect, applyAspect);
            var verifiedPubgRaw = ReadConfigValue(verifyConn, PubgProfileKey);
            var pubgVerified = VerifyPubgProfile(verifiedPubgRaw, pubgResolution, renderQuality);

            var resLabel = $"{targetWidth}×{targetHeight} ({GameLoopDisplayMapping.ClarityGearLabel(profile.ClarityGear, width, height)})";
            var qualityLabel = GameLoopDisplayMapping.PubgRenderQualityLabel(renderQuality);
            var aspectLabel = GameLoopDisplayMapping.AspectLabel(profile.IpadViewMode);
            var aspectNote = applyAspect ? $"aspect {aspectLabel}, " : "";
            var pubgLabel = $"{GameLoopDisplayMapping.PubgResolutionLabel(pubgResolution)}/{qualityLabel}";

            if (localVerified && pubgVerified)
            {
                statusNote = anyUpdated
                    ? $"Verified Configs.db ({resLabel}, {profile.MatchFps} FPS, {aspectNote}PUBG profile {pubgLabel})."
                    : $"Configs.db already up-to-date ({resLabel}, {profile.MatchFps} FPS).";
                return true;
            }

            if (localVerified && !pubgVerified)
            {
                statusNote = "Configs.db resolution/FPS verified, but the PUBG per-game profile could not be verified (close GameLoop and retry).";
                return false;
            }

            statusNote = anyUpdated
                ? "Configs.db write could not be verified."
                : $"Configs.db contains different values (expected {resLabel}, {profile.MatchFps} FPS{(applyAspect ? $", aspect {aspectLabel}" : "")}; close GameLoop and retry).";
            return false;
        }
        catch (Exception ex)
        {
            statusNote = $"Configs.db update skipped (close GameLoop first if locked): {ex.Message}";
            DiagnosticLogger.Log("Configs.db", statusNote);
            return false;
        }
    }

    public bool ActivateOfficialSmartKeymap(out string statusNote)
    {
        if (!Exists)
        {
            statusNote = "Configs.db not found.";
            return false;
        }

        var keymapSchema = PreflightSchemaCheck(requireKeymapTables: true);
        if (!keymapSchema.Ok)
        {
            statusNote = keymapSchema.Error;
            DiagnosticLogger.Log("Configs.db", "Smart keymap aborted: " + statusNote);
            return false;
        }

        try
        {
            using var conn = OpenConnection();
            Checkpoint(conn);
            SnapshotSafetyBackup();
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "UPDATE key_map_configs_cache_official SET value0 = '5' WHERE key = 'lastmodeid.unlogin.com.tencent.ig'";
                cmd.ExecuteNonQuery();
            }
            // Merge-safe: keep existing solutions map, only point lastSolutionId at official smart layout 9
            var modeRaw = ReadConfigValue(conn, "keymap_mode.unlogin.com.tencent.ig.5");
            var mode = string.IsNullOrWhiteSpace(modeRaw)
                ? new JsonObject { ["modeId"] = 5, ["solutions"] = new JsonObject() }
                : JsonNode.Parse(modeRaw)?.AsObject() ?? new JsonObject();
            mode["lastSolutionId"] = "9";
            mode["lastSolutionIdType"] = new JsonObject { ["id"] = "9", ["type"] = 1 };
            mode["modeId"] = 5;
            WriteConfigValue(conn, "keymap_mode.unlogin.com.tencent.ig.5", mode.ToJsonString());
            using (var cmd3 = conn.CreateCommand())
            {
                cmd3.CommandText = "UPDATE key_map_aux_setting SET tips = 1 WHERE pkg_name = 'com.tencent.ig'";
                cmd3.ExecuteNonQuery();
            }
            statusNote = "Activated GameLoop official Smart Key Layout (all original bindings preserved).";
            return true;
        }
        catch (Exception ex)
        {
            statusNote = $"Smart keymap activation skipped: {ex.Message}";
            DiagnosticLogger.Log("Configs.db", statusNote);
            return false;
        }
    }

    public bool ApplyDeviceProfile(DeviceProfile device, out string statusNote)
    {
        if (!Exists)
        {
            statusNote = "GameLoop Configs.db not found.";
            return false;
        }

        var schema = PreflightSchemaCheck();
        if (!schema.Ok)
        {
            statusNote = schema.Error + " Update GameLoop or verify the installation, then retry.";
            DiagnosticLogger.Log("Configs.db", "Device schema gate blocked: " + schema.Error);
            return false;
        }

        try
        {
            using var conn = OpenConnection();
            Checkpoint(conn);
            SnapshotSafetyBackup();
            using var tx = conn.BeginTransaction();

            var raw = ReadConfigValue(conn, "androws.com.tencent.ig.guest_config");
            var root = string.IsNullOrWhiteSpace(raw)
                ? new JsonObject()
                : JsonNode.Parse(raw)?.AsObject() ?? new JsonObject();

            var model = device.Model.Trim();
            var manufacturer = device.Manufacturer.Trim();
            root["javaReflects"] = new JsonArray(
                $"android.os.Build:MODEL:{model}",
                $"android.os.Build:PRODUCT:{model}",
                $"android.os.Build:BRAND:{manufacturer}",
                $"android.os.Build:MANUFACTURER:{manufacturer}"
            );

            WriteConfigValue(conn, "androws.com.tencent.ig.guest_config", root.ToJsonString(), tx);
            tx.Commit();

            var verified = ReadConfigValue(conn, "androws.com.tencent.ig.guest_config");
            if (!VerifyDeviceProfile(verified, model, manufacturer))
            {
                statusNote = "Configs.db device write could not be verified (close GameLoop and retry).";
                DiagnosticLogger.Log("Configs.db", statusNote);
                return false;
            }
            statusNote = $"Verified Configs.db device ({manufacturer} {model}).";
            return true;
        }
        catch (Exception ex)
        {
            statusNote = $"Configs.db device sync skipped: {ex.Message}";
            DiagnosticLogger.Log("Configs.db", statusNote);
            return false;
        }
    }

    /// <summary>
    /// Rotating timestamped safety pool (LOW-03): before each write phase the database is snapshotted
    /// to .nitrotac.yyyyMMdd_HHmmss.bak next to it, keeping only the newest RotatingBackupPoolSize
    /// snapshots. The legacy .nitrotac.bak is also maintained for older tooling that looks for it.
    /// Call this after any WAL checkpoint so the snapshot reflects the committed main database.
    /// </summary>
    public void SnapshotSafetyBackup()
    {
        try
        {
            var dir = Path.GetDirectoryName(_dbPath);
            if (string.IsNullOrEmpty(dir)) return;
            var fresh = Path.Combine(dir, RotatingBackupPrefix + DateTime.Now.ToString("yyyyMMdd_HHmmss") + RotatingBackupSuffix);
            File.Copy(_dbPath, fresh, overwrite: true);

            var legacy = _dbPath + ".nitrotac.bak";
            if (!File.Exists(legacy))
                File.Copy(_dbPath, legacy, overwrite: false);

            PruneRotatingBackups(_dbPath);
        }
        catch (Exception ex)
        {
            // A failed snapshot must never block the write itself (the database remains the source).
            DiagnosticLogger.Log("Configs.db", "Safety backup failed: " + ex.Message);
        }
    }

    /// <summary>Prunes the rotating pool so at most <see cref="RotatingBackupPoolSize"/> timestamped snapshots survive.</summary>
    public static void PruneRotatingBackups(string dbPath)
    {
        var dir = Path.GetDirectoryName(dbPath);
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
        var candidates = Directory.EnumerateFiles(dir, "*.bak")
            .Select(f => (FullPath: f, Name: Path.GetFileName(f)))
            .Where(x => x.Name.StartsWith(RotatingBackupPrefix, StringComparison.OrdinalIgnoreCase) &&
                        x.Name.EndsWith(RotatingBackupSuffix, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .Select(x => x.FullPath)
            .ToList();
        for (int i = RotatingBackupPoolSize; i < candidates.Count; i++)
        {
            try { File.Delete(candidates[i]); } catch { }
        }
    }

    /// <summary>Read-write connection with a 15 s busy timeout so a transient GameLoop writer is retried, not raced.</summary>
    private SqliteConnection OpenConnection()
    {
        var cs = new SqliteConnectionStringBuilder
        {
            DataSource = _dbPath,
            Mode = SqliteOpenMode.ReadWrite,
            DefaultTimeout = ConnectionBusyTimeoutSeconds
        }.ToString();
        var conn = new SqliteConnection(cs);
        conn.Open();
        return conn;
    }

    private SqliteConnection OpenReadOnlyConnection()
    {
        var cs = new SqliteConnectionStringBuilder
        {
            DataSource = _dbPath,
            Mode = SqliteOpenMode.ReadOnly,
            DefaultTimeout = ConnectionBusyTimeoutSeconds
        }.ToString();
        var conn = new SqliteConnection(cs);
        conn.Open();
        return conn;
    }

    /// <summary>Folds the WAL file into the main database; idempotent and best-effort.</summary>
    private static void Checkpoint(SqliteConnection conn)
    {
        try
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "PRAGMA wal_checkpoint(TRUNCATE);";
            cmd.ExecuteNonQuery();
        }
        catch
        {
            // Non-fatal: if the WAL cannot be truncated now, the next checkpoint catches up.
        }
    }

    internal static string? ReadConfigValue(SqliteConnection conn, string key)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT value FROM configs WHERE key = $key LIMIT 1";
        cmd.Parameters.AddWithValue("$key", key);
        return cmd.ExecuteScalar() as string;
    }

    internal static void WriteConfigValue(SqliteConnection conn, string key, string value, SqliteTransaction? tx = null)
    {
        using var upd = conn.CreateCommand();
        upd.Transaction = tx;
        upd.CommandText = "UPDATE configs SET value = $val WHERE key = $key";
        upd.Parameters.AddWithValue("$val", value);
        upd.Parameters.AddWithValue("$key", key);
        var rows = upd.ExecuteNonQuery();
        if (rows == 0)
        {
            using var ins = conn.CreateCommand();
            ins.Transaction = tx;
            ins.CommandText = "INSERT INTO configs (key, value, encrypt, json_data) VALUES ($key, $val, 0, '')";
            ins.Parameters.AddWithValue("$key", key);
            ins.Parameters.AddWithValue("$val", value);
            ins.ExecuteNonQuery();
        }
    }

    private static void SetProp(JsonObject root, string key, JsonNode? value, ref bool changed)
    {
        var existing = root[key];
        if (existing != null && value != null && JsonNode.DeepEquals(existing, value)) return;
        if (existing == null && value == null) return;
        root[key] = value;
        changed = true;
    }

    private static bool VerifyLocalUserConfig(string? raw, int targetWidth, int targetHeight, int fps, int clarity,
        int aspect, bool userSelectAspect, bool checkAspect = true)
    {
        if (string.IsNullOrWhiteSpace(raw)) return false;
        try
        {
            var root = JsonNode.Parse(raw)?.AsObject();
            if (root == null) return false;
            var arr = root["landscape_render_wnd_size"]?.AsArray();
            if (arr == null || arr.Count < 2) return false;
            if (arr[0]?.GetValue<int>() != targetWidth || arr[1]?.GetValue<int>() != targetHeight) return false;

            var targetRes = root["resolution"]?.AsArray();
            var targetSize = root["landscape_size"]?.AsArray();
            if (targetRes == null || targetRes.Count < 2 || targetSize == null || targetSize.Count < 2) return false;
            if (targetRes[0]?.GetValue<int>() != targetWidth || targetRes[1]?.GetValue<int>() != targetHeight) return false;
            if (targetSize[0]?.GetValue<int>() != targetWidth || targetSize[1]?.GetValue<int>() != targetHeight) return false;

            var coreVerified = root["frame_rate"]?.GetValue<int>() == fps &&
                               root["clarity"]?.GetValue<int>() == clarity &&
                               root["user_select_clarity"]?.GetValue<bool>() == true;
            if (!coreVerified) return false;
            if (!checkAspect) return true;
            return root["aspect_ratio"]?.GetValue<int>() == aspect &&
                   root["user_select_aspect_ratio"]?.GetValue<bool>() == userSelectAspect;
        }
        catch
        {
            return false;
        }
    }

    private static bool VerifyDeviceProfile(string? raw, string model, string manufacturer)
    {
        if (string.IsNullOrWhiteSpace(raw)) return false;
        try
        {
            var root = JsonNode.Parse(raw)?.AsObject();
            if (root?["javaReflects"] is not JsonArray arr) return false;
            var entries = arr.Select(n => n?.GetValue<string>() ?? "").ToList();
            return entries.Contains($"android.os.Build:MODEL:{model}") &&
                   entries.Contains($"android.os.Build:PRODUCT:{model}") &&
                   entries.Contains($"android.os.Build:BRAND:{manufacturer}") &&
                   entries.Contains($"android.os.Build:MANUFACTURER:{manufacturer}");
        }
        catch
        {
            return false;
        }
    }

    private static bool VerifyPubgProfile(string? raw, int resolution, int? renderQuality)
    {
        if (string.IsNullOrWhiteSpace(raw)) return false;
        try
        {
            var root = JsonNode.Parse(raw)?.AsObject();
            if (root == null) return false;
            if (root["version"]?.GetValue<int>() != 1) return false;
            if (root["resolution"]?.GetValue<int>() != resolution) return false;
            if (renderQuality.HasValue)
            {
                var q = root["render_quality"];
                return q is JsonValue qv && qv.TryGetValue<int>(out var v) && v == renderQuality.Value;
            }
            return !root.ContainsKey("render_quality");
        }
        catch
        {
            return false;
        }
    }
}
