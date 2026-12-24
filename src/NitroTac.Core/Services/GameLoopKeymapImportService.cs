using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace NitroTac.Core.Services;

public sealed record KeymapImportResult(
    bool Success,
    string Message,
    string SolutionId,
    string SolutionName,
    int ScreenshotBytes);

/// <summary>
/// Imports a ready "GL FINAL" keymap (the player's exported com.tencent.ig keymap file)
/// into GameLoop's Configs.db so a complete, playable key layout appears for the active
/// perspective (iPad or normal). The player just launches and plays.
/// </summary>
public static class GameLoopKeymapImportService
{
    public const string UserPkg = "com.tencent.ig";
    public const int KeymapModeId = 5;
    public const string BundledKeymapFileName = "com.tencent.ig.keymap.xml";

    /// <summary>Directory where NITRO TAC keeps the player's keymap file(s).</summary>
    public static string UserKeymapDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NITRO_TAC", "keymaps");

    private static string LegacyKeymapDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NITRO TAC", "keymaps");

    /// <summary>
    /// First-run seeding: copies the bundled ready keymap into the user keymap folder when the
    /// user has no keymap of their own yet. Never overwrites an existing user keymap.
    /// </summary>
    public static bool SeedBundledKeymapIfNeeded(string? bundledKeymapPath = null, string? targetDirOverride = null)
    {
        try
        {
            var targetDir = targetDirOverride ?? UserKeymapDir;
            if (targetDirOverride == null)
            {
                if (FindReadyKeymapFile() != null) return false;
            }
            else if (Directory.Exists(targetDir) &&
                     Directory.EnumerateFiles(targetDir).Any(f =>
                         f.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) ||
                         f.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)))
            {
                return false;
            }

            var source = bundledKeymapPath ??
                         Path.Combine(AppContext.BaseDirectory, "Assets", "Keymaps", BundledKeymapFileName);
            if (!File.Exists(source)) return false;

            Directory.CreateDirectory(targetDir);
            var dest = Path.Combine(targetDir, BundledKeymapFileName);
            if (File.Exists(dest)) return false;
            File.Copy(source, dest, overwrite: false);
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Finds the newest ready keymap file in NITRO_TAC\keymaps (or the legacy NITRO TAC folder).</summary>
    public static string? FindReadyKeymapFile()
    {
        try
        {
            foreach (var dir in new[] { UserKeymapDir, LegacyKeymapDir })
            {
                if (!Directory.Exists(dir)) continue;
                var found = Directory.EnumerateFiles(dir)
                    .Where(f => f.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) ||
                                f.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(File.GetLastWriteTimeUtc)
                    .FirstOrDefault();
                if (found != null) return found;
            }
            return null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Imports the ready keymap file into GameLoop's DB. GameLoop must be closed by the caller.
    /// Safe to call repeatedly — backs up Configs.db once, upserts inside a transaction and
    /// merges (never deletes) the solutions map.
    /// </summary>
    public static KeymapImportResult ImportReadyKeymap() =>
        ImportReadyKeymap(FindReadyKeymapFile(), null, enforceWriteGate: true);

    public static KeymapImportResult ImportReadyKeymap(string? keymapFile, string? dbPathOverride = null, bool enforceWriteGate = false)
    {
        var file = keymapFile;
        if (file == null || !File.Exists(file))
        {
            return new KeymapImportResult(false,
                $"No ready keymap file found in {UserKeymapDir}. Save your GL keymap export there.",
                "", "", 0);
        }

        var (solutionXml, solutionId, solutionName, screenshotBytes) = ParseKeymapFile(file);
        if (string.IsNullOrEmpty(solutionXml) || solutionId.Length == 0)
        {
            return new KeymapImportResult(false,
                $"Keymap file could not be parsed: {Path.GetFileName(file)}", solutionId, solutionName, 0);
        }

        var dbPath = dbPathOverride ?? GameLoopConfigsDbService.DefaultDbPath;
        if (!File.Exists(dbPath))
        {
            return new KeymapImportResult(false,
                "GameLoop Configs.db not found — install/open GameLoop once first.", solutionId, solutionName, 0);
        }

        if (enforceWriteGate)
        {
            var gate = GameLoopWriteGuard.EnsureReadyForDbWrite(dbPath, closeIfRunning: true);
            if (!gate.Ready)
            {
                DiagnosticLogger.Log("KeymapImport", "Write gate blocked: " + gate.Note);
                return new KeymapImportResult(false, gate.Note, solutionId, solutionName, 0);
            }
        }

        // MEDIUM-02 schema gate: refuse keymap writes into an unknown/foreign Configs.db generation.
        var schema = new GameLoopConfigsDbService(dbPath).PreflightSchemaCheck(requireKeymapTables: true);
        if (!schema.Ok)
        {
            DiagnosticLogger.Log("KeymapImport", schema.Error);
            return new KeymapImportResult(false, schema.Error, solutionId, solutionName, 0);
        }

        try
        {
            using var conn = OpenReadWrite(dbPath);
            new GameLoopConfigsDbService(dbPath).SnapshotSafetyBackup();
            using var tx = conn.BeginTransaction();

            // 1. Store the full solution (all button positions) — upsert
            UpsertKeyMapRow(conn,
                $"keymap_data.unlogin.{UserPkg}.{KeymapModeId}.{solutionId}",
                solutionXml, "0", tx);

            // 2. Register it as an available solution inside the mode map (merge, never delete others)
            var modeKey = $"keymap_mode.unlogin.{UserPkg}.{KeymapModeId}";
            var modeRaw = ReadRow(conn, modeKey);
            var mode = string.IsNullOrWhiteSpace(modeRaw)
                ? new JsonObject { ["modeId"] = KeymapModeId, ["solutions"] = new JsonObject() }
                : JsonNode.Parse(modeRaw)?.AsObject() ?? new JsonObject();
            if (mode["solutions"] is not JsonObject solutions)
                mode["solutions"] = solutions = new JsonObject();
            solutions[solutionId] = new JsonObject
            {
                ["inputType"] = 1,
                ["level"] = 0,
                ["solutionId"] = solutionId,
                ["solutionName"] = solutionName,
                ["sourceDesc"] = new JsonObject { ["solutionId"] = solutionId, ["sourceType"] = 0 }
            };
            mode["lastSolutionId"] = solutionId;
            mode["lastSolutionIdType"] = new JsonObject { ["id"] = solutionId, ["type"] = 0 };
            WriteRow(conn, modeKey, mode.ToJsonString(), tx);

            // 3. Remember this mode was used most recently
            UpsertKeyMapRow(conn, $"lastmodeid.unlogin.{UserPkg}", KeymapModeId.ToString(), "", tx);

            // 4. Screenshot preview (so the keymap editor shows the HUD image with all buttons)
            if (screenshotBytes.Length > 0)
            {
                var sql =
                    "UPDATE key_map_screenshot SET pic = $pic WHERE pkg_name = $pkg AND mode_id = $mode AND solution_id = $sol;";
                using var upd = conn.CreateCommand();
                upd.Transaction = tx;
                upd.CommandText = sql;
                upd.Parameters.AddWithValue("$pic", (byte[])screenshotBytes);
                upd.Parameters.AddWithValue("$pkg", UserPkg);
                upd.Parameters.AddWithValue("$mode", KeymapModeId.ToString());
                upd.Parameters.AddWithValue("$sol", solutionId);
                if (upd.ExecuteNonQuery() == 0)
                {
                    using var ins = conn.CreateCommand();
                    ins.Transaction = tx;
                    ins.CommandText =
                        "INSERT INTO key_map_screenshot (pkg_name, mode_id, solution_id, pic) VALUES ($pkg, $mode, $sol, $pic);";
                    ins.Parameters.AddWithValue("$pkg", UserPkg);
                    ins.Parameters.AddWithValue("$mode", KeymapModeId.ToString());
                    ins.Parameters.AddWithValue("$sol", solutionId);
                    ins.Parameters.AddWithValue("$pic", (byte[])screenshotBytes);
                    ins.ExecuteNonQuery();
                }
            }

            // 5. Make sure keybinding tips/visibility are on so the layout shows fully in-game
            using (var aux = conn.CreateCommand())
            {
                aux.Transaction = tx;
                aux.CommandText =
                    "INSERT INTO key_map_aux_setting (pkg_name, tips, remark) VALUES ($pkg, 1, 0) " +
                    "ON CONFLICT(pkg_name) DO UPDATE SET tips = 1;";
                aux.Parameters.AddWithValue("$pkg", UserPkg);
                aux.ExecuteNonQuery();
            }

            tx.Commit();

            var stored = ReadRow(conn, $"keymap_data.unlogin.{UserPkg}.{KeymapModeId}.{solutionId}");
            if (!GameLoopKeymapTransform.IsStoredEquivalent(stored, solutionXml))
            {
                return new KeymapImportResult(false,
                    "Keymap was written but could not be verified in Configs.db.", solutionId, solutionName, 0);
            }

            return new KeymapImportResult(true,
                $"Ready keymap '{solutionName}' imported — full button layout active for perspective {KeymapModeId}.",
                solutionId, solutionName, screenshotBytes.Length);
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Log("KeymapImport", ex.Message);
            return new KeymapImportResult(false,
                $"Keymap import failed (close GameLoop first if it is running): {ex.Message}",
                solutionId, solutionName, 0);
        }
    }

    /// <summary>Reads the ready keymap screenshot back out of the DB (for the NITRO TAC HUD canvas).</summary>
    public static byte[]? ReadSolutionScreenshot(string? solutionId = null)
    {
        try
        {
            if (!File.Exists(GameLoopConfigsDbService.DefaultDbPath))
                return null;
            using var conn = OpenReadOnly(GameLoopConfigsDbService.DefaultDbPath);
            using var cmd = conn.CreateCommand();
            if (solutionId is { Length: > 0 })
            {
                cmd.CommandText = "SELECT pic FROM key_map_screenshot WHERE pkg_name = $pkg AND solution_id = $sol LIMIT 1;";
                cmd.Parameters.AddWithValue("$pkg", UserPkg);
                cmd.Parameters.AddWithValue("$sol", solutionId);
            }
            else
            {
                cmd.CommandText = "SELECT pic FROM key_map_screenshot WHERE pkg_name = $pkg ORDER BY rowid DESC LIMIT 1;";
                cmd.Parameters.AddWithValue("$pkg", UserPkg);
            }
            var val = cmd.ExecuteScalar();
            return val is byte[] b ? b : null;
        }
        catch
        {
            return null;
        }
    }

    // ---------------- parsing ----------------

    public sealed record ParsedKeymap(string SolutionXml, string SolutionId, string SolutionName, byte[] Screenshot);

    public static ParsedKeymap ParseKeymapFile(string path) =>
        ParseKeymapContent(File.ReadAllText(path), new FileInfo(path).LastWriteTimeUtc.Ticks);

    public static ParsedKeymap ParseKeymapContent(string text, long fallbackSeed)
    {
        // The file is a KeyMapFileData wrapper: <Screenshot><RawData>base64…</RawData></Screenshot>
        // followed by <Item …><KeyMapMode …><KeyMapSolution …>mappings…</KeyMapSolution>…</Item>
        var solutionMatch =
            Regex.Match(text, @"<KeyMapSolution\b[^>]*>.*?</KeyMapSolution>", RegexOptions.Singleline);
        var solutionXml = solutionMatch.Success ? solutionMatch.Value : "";

        var idMatch = Regex.Match(solutionXml, @"SolutionID=""[^0-9]*(\d+)");
        var solutionId = idMatch.Success ? idMatch.Groups[1].Value : "";
        if (solutionId.Length == 0 && solutionXml.Length > 0)
            solutionId = "1000" + fallbackSeed % 9000000000;

        var nameMatch = Regex.Match(solutionXml, @"SolutionName=""([^""]*)""");
        var solutionName = nameMatch.Success && nameMatch.Groups[1].Value.Trim().Length > 0
            ? nameMatch.Groups[1].Value.Trim()
            : "Ready Keymap";

        byte[] screenshot = [];
        var raw = Regex.Match(text, @"<RawData>([A-Za-z0-9+/=]+)</RawData>");
        if (raw.Success)
        {
            try { screenshot = Convert.FromBase64String(raw.Groups[1].Value); }
            catch { }
        }

        return new ParsedKeymap(solutionXml, solutionId, solutionName, screenshot);
    }

    // ---------------- db helpers ----------------

    internal static SqliteConnection OpenReadWrite(string dbPath)
    {
        var cs = new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            Mode = SqliteOpenMode.ReadWrite,
            // 15 s busy timeout: a transient GameLoop writer (TAC/GLABox backend) is retried, not raced.
            DefaultTimeout = 15
        }.ToString();
        var conn = new SqliteConnection(cs);
        conn.Open();
        // Truncate any stale WAL so this write phase starts from the committed main database.
        try
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "PRAGMA wal_checkpoint(TRUNCATE);";
            cmd.ExecuteNonQuery();
        }
        catch
        {
            // Best-effort; a failed checkpoint must not block keymap import.
        }
        return conn;
    }

    internal static SqliteConnection OpenReadOnly(string dbPath)
    {
        var cs = new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            Mode = SqliteOpenMode.ReadOnly,
            DefaultTimeout = 5
        }.ToString();
        var conn = new SqliteConnection(cs);
        conn.Open();
        return conn;
    }

    internal static string? ReadRow(SqliteConnection conn, string key)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT value0 FROM key_map_configs_cache_official WHERE key = $key LIMIT 1;";
        cmd.Parameters.AddWithValue("$key", key);
        return cmd.ExecuteScalar() as string;
    }

    internal static void WriteRow(SqliteConnection conn, string key, string value, SqliteTransaction? tx = null)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "UPDATE key_map_configs_cache_official SET value0 = $v WHERE key = $key;";
        cmd.Parameters.AddWithValue("$v", value);
        cmd.Parameters.AddWithValue("$key", key);
        if (cmd.ExecuteNonQuery() == 0)
        {
            using var ins = conn.CreateCommand();
            ins.Transaction = tx;
            ins.CommandText = "INSERT INTO key_map_configs_cache_official (key, value0) VALUES ($key, $v);";
            ins.Parameters.AddWithValue("$key", key);
            ins.Parameters.AddWithValue("$v", value);
            ins.ExecuteNonQuery();
        }
    }

    internal static void UpsertKeyMapRow(SqliteConnection conn, string key, string value0, string value1, SqliteTransaction? tx = null)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText =
            "INSERT INTO key_map_configs_cache_official (key, value0, value1) VALUES ($key, $v0, $v1) " +
            "ON CONFLICT(key) DO UPDATE SET value0 = $v0, value1 = $v1;";
        cmd.Parameters.AddWithValue("$key", key);
        cmd.Parameters.AddWithValue("$v0", value0);
        cmd.Parameters.AddWithValue("$v1", value1);
        cmd.ExecuteNonQuery();
    }
}
