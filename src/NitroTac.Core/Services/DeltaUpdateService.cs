using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace NitroTac.Core.Services;

public sealed class PreparedPatch
{
    public string StagingDirectory { get; init; } = string.Empty;
    public IReadOnlyList<string> Files { get; init; } = [];
    public IReadOnlyList<string> RemovedFiles { get; init; } = [];
}

public static class DeltaUpdateService
{
    public const string ManifestFileName = "patch-manifest.json";

    public static bool TryPreparePatch(
        string zipPath,
        string stagingDirectory,
        Version currentVersion,
        Version targetVersion,
        out PreparedPatch? prepared,
        out string error)
    {
        prepared = null;
        error = string.Empty;
        try
        {
            if (!File.Exists(zipPath))
            {
                error = "The downloaded patch archive was not found.";
                return false;
            }

            var staging = Path.GetFullPath(stagingDirectory);
            if (Directory.Exists(staging))
                Directory.Delete(staging, recursive: true);
            Directory.CreateDirectory(staging);

            using (var archive = ZipFile.OpenRead(zipPath))
            {
                var seenEntries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var entry in archive.Entries)
                {
                    var rel = NormalizeRelative(entry.FullName);
                    if (rel.Length == 0) continue;
                    if (!IsSafeRelativePath(staging, rel))
                    {
                        error = "The patch archive contains an unsafe path.";
                        Cleanup(staging);
                        return false;
                    }
                    if (!seenEntries.Add(rel))
                    {
                        error = "The patch archive contains duplicate entries.";
                        Cleanup(staging);
                        return false;
                    }
                    var destination = Path.GetFullPath(Path.Combine(staging, rel.Replace('/', Path.DirectorySeparatorChar)));
                    if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\'))
                    {
                        Directory.CreateDirectory(destination);
                        continue;
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                    using var input = entry.Open();
                    using var output = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None);
                    input.CopyTo(output);
                }
            }

            var manifestPath = Path.Combine(staging, ManifestFileName);
            if (!File.Exists(manifestPath))
            {
                error = "The patch archive does not contain " + ManifestFileName + ".";
                Cleanup(staging);
                return false;
            }

            using var doc = JsonDocument.Parse(File.ReadAllText(manifestPath));
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                error = "The patch manifest is invalid.";
                Cleanup(staging);
                return false;
            }

            var format = GetInt(root, "format");
            var versionText = GetString(root, "version");
            var baseVersionText = GetString(root, "baseVersion");
            if (format != 1)
            {
                error = "Unsupported patch format.";
                Cleanup(staging);
                return false;
            }
            if (!VersionsEqual(versionText, targetVersion))
            {
                error = $"Patch target version {versionText} does not match release version {UpdateService.FormatVersion(targetVersion)}.";
                Cleanup(staging);
                return false;
            }
            if (!VersionsEqual(baseVersionText, currentVersion))
            {
                error = $"Patch base version {baseVersionText} does not match installed version {UpdateService.FormatVersion(currentVersion)}.";
                Cleanup(staging);
                return false;
            }

            var files = new List<string>();
            var removed = new List<string>();
            var manifestSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ManifestFileName };

            if (root.TryGetProperty("files", out var filesEl) && filesEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in filesEl.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object) continue;
                    var rel = NormalizeRelative(GetString(item, "path"));
                    var sha = GetString(item, "sha256").Trim().ToLowerInvariant();
                    var size = GetLong(item, "size");
                    if (!IsSafeRelativePath(staging, rel) || rel.Length == 0 || sha.Length != 64 || !sha.All(Uri.IsHexDigit))
                    {
                        error = "The patch manifest contains an invalid file entry.";
                        Cleanup(staging);
                        return false;
                    }
                    if (!manifestSet.Add(rel))
                    {
                        error = "The patch manifest lists a file more than once.";
                        Cleanup(staging);
                        return false;
                    }
                    var source = Path.GetFullPath(Path.Combine(staging, rel.Replace('/', Path.DirectorySeparatorChar)));
                    if (!File.Exists(source))
                    {
                        error = "The patch archive is missing " + rel + ".";
                        Cleanup(staging);
                        return false;
                    }
                    var info = new FileInfo(source);
                    if (size >= 0 && info.Length != size)
                    {
                        error = "The patch file size does not match for " + rel + ".";
                        Cleanup(staging);
                        return false;
                    }
                    using (var fs = File.OpenRead(source))
                    {
                        var actual = Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant();
                        if (!string.Equals(actual, sha, StringComparison.Ordinal))
                        {
                            error = "The patch file hash does not match for " + rel + ".";
                            Cleanup(staging);
                            return false;
                        }
                    }
                    files.Add(rel);
                }
            }

            if (root.TryGetProperty("removed", out var removedEl) && removedEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in removedEl.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.String) continue;
                    var rel = NormalizeRelative(item.GetString() ?? string.Empty);
                    if (!IsSafeRelativePath(staging, rel) || rel.Length == 0 || !manifestSet.Add(rel))
                    {
                        error = "The patch manifest contains an invalid removed file entry.";
                        Cleanup(staging);
                        return false;
                    }
                    removed.Add(rel);
                }
            }

            if (files.Count == 0 && removed.Count == 0)
            {
                error = "The patch contains no changes.";
                Cleanup(staging);
                return false;
            }

            var manifestReal = Path.GetFullPath(manifestPath);
            var stagingPrefix = staging + Path.DirectorySeparatorChar;
            foreach (var existing in Directory.EnumerateFiles(staging, "*", SearchOption.AllDirectories))
            {
                var full = Path.GetFullPath(existing);
                if (string.Equals(full, manifestReal, StringComparison.OrdinalIgnoreCase)) continue;
                var rel = Path.GetRelativePath(staging, full).Replace('\\', '/');
                if (!manifestSet.Contains(rel))
                {
                    error = "The patch archive contains an undeclared file: " + rel + ".";
                    Cleanup(staging);
                    return false;
                }
                if (!full.StartsWith(stagingPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    error = "The patch archive contains an unsafe path.";
                    Cleanup(staging);
                    return false;
                }
            }

            prepared = new PreparedPatch { StagingDirectory = staging, Files = files, RemovedFiles = removed };
            return true;
        }
        catch (Exception ex)
        {
            error = "Could not prepare the incremental patch: " + ex.Message;
            try
            {
                if (!string.IsNullOrWhiteSpace(stagingDirectory) && Directory.Exists(stagingDirectory))
                    Directory.Delete(stagingDirectory, recursive: true);
            }
            catch { }
            prepared = null;
            return false;
        }
    }

    public static string BuildApplyScript(
        PreparedPatch patch,
        string installDirectory,
        int waitPid,
        string logPath,
        string exeName = "NitroTac.exe")
    {
        var staging = Path.GetFullPath(patch.StagingDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var target = Path.GetFullPath(installDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var backup = Path.Combine(staging, "_backup");
        var files = string.Join(", ", patch.Files.Select(f => Quote(f.Replace('/', '\\'))));
        var removed = string.Join(", ", patch.RemovedFiles.Select(f => Quote(f.Replace('/', '\\'))));

        var sb = new StringBuilder();
        sb.AppendLine("$ErrorActionPreference = 'Stop'");
        sb.AppendLine("$log = " + Quote(Path.GetFullPath(logPath)));
        sb.AppendLine("function Write-Log([string]$m) { try { Add-Content -LiteralPath $log -Value ((Get-Date).ToString('o') + ' ' + $m) -Encoding UTF8 } catch { } }");
        sb.AppendLine("$source = " + Quote(staging));
        sb.AppendLine("$target = " + Quote(target));
        sb.AppendLine("$backup = " + Quote(backup));
        sb.AppendLine("$exe = Join-Path $target " + Quote(exeName));
        sb.AppendLine("$waitPid = " + waitPid);
        sb.AppendLine("$files = @(" + files + ")");
        sb.AppendLine("$removed = @(" + removed + ")");
        sb.AppendLine("$copied = @()");
        sb.AppendLine("$removedDone = @()");
        sb.AppendLine("try {");
        sb.AppendLine("  Write-Log 'apply patch started'");
        sb.AppendLine("  for ($i = 0; $i -lt 240; $i++) { if (-not (Get-Process -Id $waitPid -ErrorAction SilentlyContinue)) { break }; Start-Sleep -Milliseconds 250 }");
        sb.AppendLine("  Start-Sleep -Milliseconds 600");
        sb.AppendLine("  try {");
        sb.AppendLine("    foreach ($rel in $files) {");
        sb.AppendLine("      $src = Join-Path $source $rel");
        sb.AppendLine("      $dst = Join-Path $target $rel");
        sb.AppendLine("      $dstDir = Split-Path -Parent $dst");
        sb.AppendLine("      if ($dstDir -and -not (Test-Path -LiteralPath $dstDir)) { New-Item -ItemType Directory -Path $dstDir -Force | Out-Null }");
        sb.AppendLine("      if (Test-Path -LiteralPath $dst) {");
        sb.AppendLine("        $bk = Join-Path $backup $rel");
        sb.AppendLine("        $bkDir = Split-Path -Parent $bk");
        sb.AppendLine("        if ($bkDir -and -not (Test-Path -LiteralPath $bkDir)) { New-Item -ItemType Directory -Path $bkDir -Force | Out-Null }");
        sb.AppendLine("        if (-not (Test-Path -LiteralPath $bk)) { Copy-Item -LiteralPath $dst -Destination $bk -Force }");
        sb.AppendLine("      }");
        sb.AppendLine("      $ok = $false");
        sb.AppendLine("      for ($try = 0; $try -lt 12 -and -not $ok; $try++) {");
        sb.AppendLine("        try { Copy-Item -LiteralPath $src -Destination $dst -Force; $ok = $true } catch { Start-Sleep -Milliseconds 400 }");
        sb.AppendLine("      }");
        sb.AppendLine("      if (-not $ok) { throw \"Could not replace $rel\" }");
        sb.AppendLine("      $copied += $rel");
        sb.AppendLine("    }");
        sb.AppendLine("    foreach ($rel in $removed) {");
        sb.AppendLine("      $dst = Join-Path $target $rel");
        sb.AppendLine("      if (Test-Path -LiteralPath $dst) {");
        sb.AppendLine("        $bk = Join-Path $backup $rel");
        sb.AppendLine("        $bkDir = Split-Path -Parent $bk");
        sb.AppendLine("        if ($bkDir -and -not (Test-Path -LiteralPath $bkDir)) { New-Item -ItemType Directory -Path $bkDir -Force | Out-Null }");
        sb.AppendLine("        if (-not (Test-Path -LiteralPath $bk)) { Copy-Item -LiteralPath $dst -Destination $bk -Force }");
        sb.AppendLine("        $ok = $false");
        sb.AppendLine("        for ($try = 0; $try -lt 12 -and -not $ok; $try++) {");
        sb.AppendLine("          try { Remove-Item -LiteralPath $dst -Force; $ok = $true } catch { Start-Sleep -Milliseconds 400 }");
        sb.AppendLine("        }");
        sb.AppendLine("        if (-not $ok) { throw \"Could not remove $rel\" }");
        sb.AppendLine("        $removedDone += $rel");
        sb.AppendLine("      }");
        sb.AppendLine("    }");
        sb.AppendLine("    Write-Log 'OK'");
        sb.AppendLine("  } catch {");
        sb.AppendLine("    Write-Log ('ERROR ' + $_.Exception.Message + ' - rolling back')");
        sb.AppendLine("    foreach ($rel in $copied) {");
        sb.AppendLine("      $bk = Join-Path $backup $rel");
        sb.AppendLine("      $dst = Join-Path $target $rel");
        sb.AppendLine("      if (Test-Path -LiteralPath $bk) { try { Copy-Item -LiteralPath $bk -Destination $dst -Force } catch { Write-Log ('ROLLBACK ERROR ' + $rel) } }");
        sb.AppendLine("    }");
        sb.AppendLine("    foreach ($rel in $removedDone) {");
        sb.AppendLine("      $bk = Join-Path $backup $rel");
        sb.AppendLine("      $dst = Join-Path $target $rel");
        sb.AppendLine("      if (Test-Path -LiteralPath $bk) { try { Copy-Item -LiteralPath $bk -Destination $dst -Force } catch { Write-Log ('ROLLBACK ERROR ' + $rel) } }");
        sb.AppendLine("    }");
        sb.AppendLine("  }");
        sb.AppendLine("} catch {");
        sb.AppendLine("  Write-Log ('FATAL ' + $_.Exception.Message)");
        sb.AppendLine("} finally {");
        sb.AppendLine("  Start-Sleep -Milliseconds 300");
        sb.AppendLine("  try {");
        sb.AppendLine("    if (-not (Get-Process -Id $waitPid -ErrorAction SilentlyContinue)) {");
        sb.AppendLine("      Start-Process -FilePath $exe -WorkingDirectory $target | Out-Null");
        sb.AppendLine("      Write-Log 'LAUNCHED'");
        sb.AppendLine("    }");
        sb.AppendLine("  } catch { Write-Log ('RELAUNCH ERROR ' + $_.Exception.Message) }");
        sb.AppendLine("}");
        return sb.ToString();
    }

    private static string Quote(string value) => "'" + value.Replace("'", "''") + "'";

    private static string NormalizeRelative(string path)
    {
        var normalized = path.Replace('\\', '/').Trim();
        while (normalized.EndsWith('/')) normalized = normalized[..^1];
        return normalized;
    }

    private static bool IsSafeRelativePath(string root, string relative)
    {
        if (string.IsNullOrWhiteSpace(relative)) return false;
        var normalized = relative.Replace('\\', '/');
        if (normalized.StartsWith('/') || normalized.Contains(':')) return false;
        var parts = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0 || parts.Any(p => p == "." || p == "..")) return false;
        try
        {
            var rootFull = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var candidate = Path.GetFullPath(Path.Combine(root, normalized.Replace('/', Path.DirectorySeparatorChar)));
            return candidate.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static bool VersionsEqual(string? text, Version expected)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        if (!UpdateService.TryParseTagVersion(text, out var parsed)) return false;
        return UpdateService.NormalizeVersion(parsed) == UpdateService.NormalizeVersion(expected);
    }

    private static string GetString(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var el) && el.ValueKind == JsonValueKind.String ? el.GetString() ?? string.Empty : string.Empty;

    private static long GetLong(JsonElement obj, string name)
    {
        if (obj.TryGetProperty(name, out var el) && el.ValueKind == JsonValueKind.Number && el.TryGetInt64(out var value))
            return value;
        return -1;
    }

    private static int GetInt(JsonElement obj, string name)
    {
        if (obj.TryGetProperty(name, out var el) && el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out var value))
            return value;
        return -1;
    }

    private static void Cleanup(string staging)
    {
        try
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        }
        catch { }
    }
}
