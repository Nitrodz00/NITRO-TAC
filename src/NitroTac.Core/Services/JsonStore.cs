using System.Text.Json;
using System.Text.Json.Serialization;

namespace NitroTac.Core.Services;

public sealed class JsonStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly object _sync = new();
    public string BaseDirectory { get; }

    public JsonStore(string? baseDirectoryOverride = null)
    {
        BaseDirectory = Path.GetFullPath(baseDirectoryOverride ??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NITRO_TAC"));
        Directory.CreateDirectory(BaseDirectory);
    }

    /// <summary>Combines a path inside the store; rejects rooted paths and ".." traversal outside BaseDirectory.</summary>
    public string GetPath(params string[] segments)
    {
        var baseFull = Path.GetFullPath(BaseDirectory);
        if (segments == null || segments.Length == 0)
            return baseFull;
        var all = new string[segments.Length + 1];
        all[0] = baseFull;
        Array.Copy(segments, 0, all, 1, segments.Length);
        var full = Path.GetFullPath(Path.Combine(all));
        var root = baseFull.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (!string.Equals(full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), root, StringComparison.OrdinalIgnoreCase) &&
            !full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Path escapes the NITRO TAC data directory.", nameof(segments));
        return full;
    }

    public T Load<T>(string relativeFile, Func<T> fallbackFactory)
    {
        var path = GetPath(relativeFile);
        if (!File.Exists(path))
            return fallbackFactory();

        try
        {
            string json;
            lock (_sync)
            {
                json = File.ReadAllText(path);
            }
            return JsonSerializer.Deserialize<T>(json, Options) ?? fallbackFactory();
        }
        catch (Exception ex)
        {
            LogError(relativeFile, ex);
            return fallbackFactory();
        }
    }

    private void LogError(string relativeFile, Exception ex)
    {
        try
        {
            var logPath = GetPath("error.log");
            var line = $"[{DateTimeOffset.UtcNow:O}] Failed to load {relativeFile}: {ex.GetType().Name}: {ex.Message}{Environment.NewLine}";
            lock (_sync)
            {
                File.AppendAllText(logPath, line);
            }
        }
        catch
        {
        }
    }

    public void Save<T>(string relativeFile, T value)
    {
        var path = GetPath(relativeFile);
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var json = JsonSerializer.Serialize(value, Options);
        lock (_sync)
        {
            // Unique temp name + lock: concurrent saves of the same file can no longer collide on a shared .tmp.
            var tempPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(tempPath, json);
                File.Move(tempPath, path, overwrite: true);
            }
            catch
            {
                try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
                throw;
            }
        }
    }

    public string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);

    /// <summary>Safe JSON parse for imported/edited files: returns null instead of throwing on malformed JSON.</summary>
    public T? Deserialize<T>(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(json, Options);
        }
        catch (JsonException)
        {
            return default;
        }
        catch (NotSupportedException)
        {
            return default;
        }
    }

    public bool DeleteFile(string relativeFile)
    {
        var path = GetPath(relativeFile);
        try
        {
            lock (_sync)
            {
                if (!File.Exists(path))
                    return false;
                File.Delete(path);
                return true;
            }
        }
        catch
        {
            return false;
        }
    }
}
