using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using NitroTac.Core.Models;

namespace NitroTac.Core.Services;

public sealed class GameLoopConfigsDbService
{
    public const string PubgProfileKey = "gameloop.game_display.profile.pubgm_global";
    public const string PubgLocalConfigKey = "androws.com.tencent.ig.local_user_config";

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
    /// Updates GameLoop 7.x Configs.db selectively (only when values differ),
    /// preserves original keymapping tables/settings untouched, and verifies written values.
    /// Target render size comes from the explicit Quality gear (4K/2K/…) or base resolution,
    /// adapted to the Window aspect via <paramref name="canvasAspect"/> (or profile.IpadViewMode),
    /// and is written explicitly to resolution/landscape_size/landscape_render_wnd_size so the
    /// emulator creates a virtual display of that size regardless of the Windows desktop size.
    /// Aspect is only written when <paramref name="applyAspect"/> is true.
    /// </summary>
    public bool ApplyDisplaySettings(DisplayProfile profile, out string statusNote, bool applyAspect = true, double? canvasAspect = null)
    {
        if (!Exists)
        {
            statusNote = "GameLoop Configs.db not found (saved locally only).";
            return false;
        }

        try
        {
            CreateSafetyBackupIfMissing();
            using var conn = OpenConnection();
            using var tx = conn.BeginTransaction();
            bool anyUpdated = false;

            var width = profile.Width;
            var height = profile.Height;
            var targetClarity = GameLoopDisplayMapping.ClarityForProfile(profile.ClarityGear, width, height);
            var aspect = canvasAspect ?? GameLoopDisplayMapping.AspectRatioFor(profile.IpadViewMode);
            var (targetWidth, targetHeight) = GameLoopDisplayMapping.TargetDimensions(profile.ClarityGear, width, height, aspect);
            var (targetAspect, userSelectAspect) = GameLoopDisplayMapping.AspectFor(profile.IpadViewMode);
            var renderQuality = GameLoopDisplayMapping.PubgRenderQuality(profile.Quality);
            var pubgResolution = GameLoopDisplayMapping.PubgResolutionFor(targetWidth, targetHeight);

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

            // 5. Verify written values actually persisted in SQLite (parse JSON, no substring guesses)
            var verifiedRaw = ReadConfigValue(conn, PubgLocalConfigKey);
            var localVerified = VerifyLocalUserConfig(verifiedRaw, targetWidth, targetHeight,
                profile.MatchFps, targetClarity, targetAspect, userSelectAspect, applyAspect);
            var verifiedPubgRaw = ReadConfigValue(conn, PubgProfileKey);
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

        try
        {
            CreateSafetyBackupIfMissing();
            using var conn = OpenConnection();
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

        try
        {
            CreateSafetyBackupIfMissing();
            using var conn = OpenConnection();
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
                return false;
            }
            statusNote = $"Verified Configs.db device ({manufacturer} {model}).";
            return true;
        }
        catch (Exception ex)
        {
            statusNote = $"Configs.db device sync skipped: {ex.Message}";
            return false;
        }
    }

    private void CreateSafetyBackupIfMissing()
    {
        var bak = _dbPath + ".nitrotac.bak";
        if (!File.Exists(bak))
            File.Copy(_dbPath, bak, overwrite: false);
    }

    private SqliteConnection OpenConnection()
    {
        var cs = new SqliteConnectionStringBuilder
        {
            DataSource = _dbPath,
            Mode = SqliteOpenMode.ReadWrite,
            DefaultTimeout = 3
        }.ToString();
        var conn = new SqliteConnection(cs);
        conn.Open();
        return conn;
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
