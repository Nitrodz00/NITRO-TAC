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
    public string BaseVersion { get; init; } = string.Empty;
    public string TargetVersion { get; init; } = string.Empty;
    public string ManifestSha256 { get; init; } = string.Empty;
    public IReadOnlyDictionary<string, string> FileSha256 { get; init; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
}

public static class DeltaUpdateService
{
    public const string ManifestFileName = "patch-manifest.json";
    public const string MarkerFileName = ".nitrotac-update.json";
    public const string ApplyMutexName = @"Local\NitroTacUpdateApply";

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
                    if (string.Equals(rel, MarkerFileName, StringComparison.OrdinalIgnoreCase))
                    {
                        error = "The patch archive contains a reserved file.";
                        Cleanup(staging);
                        return false;
                    }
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
            var manifestBytes = File.ReadAllBytes(manifestPath);
            var manifestHash = Convert.ToHexString(SHA256.HashData(manifestBytes)).ToLowerInvariant();

            using var doc = JsonDocument.Parse(manifestBytes);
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
            var fileHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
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
                    if (string.Equals(rel, MarkerFileName, StringComparison.OrdinalIgnoreCase))
                    {
                        error = "The patch manifest contains a reserved file entry.";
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
                    fileHashes[rel] = sha;
                }
            }

            if (root.TryGetProperty("removed", out var removedEl) && removedEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in removedEl.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.String) continue;
                    var rel = NormalizeRelative(item.GetString() ?? string.Empty);
                    if (!IsSafeRelativePath(staging, rel) || rel.Length == 0 ||
                        string.Equals(rel, MarkerFileName, StringComparison.OrdinalIgnoreCase) || !manifestSet.Add(rel))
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

            prepared = new PreparedPatch
            {
                StagingDirectory = staging,
                Files = files,
                RemovedFiles = removed,
                BaseVersion = UpdateService.FormatVersion(currentVersion),
                TargetVersion = UpdateService.FormatVersion(targetVersion),
                ManifestSha256 = manifestHash,
                FileSha256 = fileHashes
            };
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

    public static bool TryValidateApplyTarget(PreparedPatch? patch, string installDirectory, out string error)
    {
        error = string.Empty;
        if (patch == null)
        {
            error = "The prepared patch is missing.";
            return false;
        }
        try
        {
            var target = Path.GetFullPath(installDirectory)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (!Directory.Exists(target))
            {
                error = "The installation directory does not exist.";
                return false;
            }
            foreach (var rel in patch.Files.Concat(patch.RemovedFiles))
            {
                if (!IsSafeRelativePath(target, rel))
                {
                    error = "The patch contains an unsafe target path: " + rel;
                    return false;
                }
                if (string.Equals(rel, MarkerFileName, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(rel, ManifestFileName, StringComparison.OrdinalIgnoreCase))
                {
                    error = "The patch tries to modify a reserved update file: " + rel;
                    return false;
                }
            }
            return true;
        }
        catch (Exception ex)
        {
            error = "Could not validate the installation directory: " + ex.Message;
            return false;
        }
    }

    public static string BuildApplyScript(
        PreparedPatch patch,
        string installDirectory,
        int waitPid,
        string logPath,
        string exeName = "NitroTac.exe",
        bool waitForProcess = true,
        bool relaunch = true,
        int retryCount = 12,
        int retryDelayMs = 400,
        int processWaitAttempts = 240,
        int processWaitDelayMs = 250,
        int settleDelayMs = 600)
    {
        if (!TryValidateApplyTarget(patch, installDirectory, out var validationError))
            throw new ArgumentException(validationError, nameof(patch));
        if (string.IsNullOrWhiteSpace(exeName) ||
            exeName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            exeName.Contains("..", StringComparison.Ordinal))
            throw new ArgumentException("Invalid executable name.", nameof(exeName));

        var staging = Path.GetFullPath(patch.StagingDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var target = Path.GetFullPath(installDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var backup = Path.Combine(staging, "_backup");
        var files = string.Join(", ", patch.Files.Select(f => Quote(f.Replace('/', '\\'))));
        var removed = string.Join(", ", patch.RemovedFiles.Select(f => Quote(f.Replace('/', '\\'))));
        var hashes = string.Join("; ", patch.Files.Select(f =>
            Quote(f.Replace('/', '\\')) + " = " +
            Quote(patch.FileSha256.TryGetValue(f, out var sha) ? sha : string.Empty)));
        static string PdBool(bool value) => value ? "$true" : "$false";

        var sb = new StringBuilder();
        sb.AppendLine("$ErrorActionPreference = 'Stop'");
        sb.AppendLine("$log = " + Quote(Path.GetFullPath(logPath)));
        sb.AppendLine("function Write-Log([string]$m) { try { Add-Content -LiteralPath $log -Value ((Get-Date).ToString('o') + ' ' + $m) -Encoding UTF8 } catch { } }");
        sb.AppendLine("function Get-Sha256([string]$path) {");
        sb.AppendLine("  $sha = [System.Security.Cryptography.SHA256]::Create()");
        sb.AppendLine("  try {");
        sb.AppendLine("    $stream = [System.IO.File]::OpenRead($path)");
        sb.AppendLine("    try { return ([System.BitConverter]::ToString($sha.ComputeHash($stream))).Replace('-', '').ToLowerInvariant() } finally { $stream.Dispose() }");
        sb.AppendLine("  } finally { $sha.Dispose() }");
        sb.AppendLine("}");
        sb.AppendLine("$source = " + Quote(staging));
        sb.AppendLine("$target = " + Quote(target));
        sb.AppendLine("$backup = " + Quote(backup));
        sb.AppendLine("$exe = Join-Path $target " + Quote(exeName));
        sb.AppendLine("$marker = Join-Path $target " + Quote(MarkerFileName));
        sb.AppendLine("$waitPid = " + waitPid);
        sb.AppendLine("$files = @(" + files + ")");
        sb.AppendLine("$removed = @(" + removed + ")");
        sb.AppendLine("$hashes = @{ " + hashes + " }");
        sb.AppendLine("$baseVersion = " + Quote(patch.BaseVersion));
        sb.AppendLine("$targetVersion = " + Quote(patch.TargetVersion));
        sb.AppendLine("$manifestHash = " + Quote(patch.ManifestSha256));
        sb.AppendLine("$mutexName = " + Quote(ApplyMutexName));
        sb.AppendLine("$retryCount = " + Math.Max(1, retryCount));
        sb.AppendLine("$retryDelayMs = " + Math.Max(0, retryDelayMs));
        sb.AppendLine("$waitAttempts = " + Math.Max(0, processWaitAttempts));
        sb.AppendLine("$waitDelayMs = " + Math.Max(0, processWaitDelayMs));
        sb.AppendLine("$settleDelayMs = " + Math.Max(0, settleDelayMs));
        sb.AppendLine("$shouldWait = " + PdBool(waitForProcess));
        sb.AppendLine("$shouldRelaunch = " + PdBool(relaunch));
        sb.AppendLine("$copied = @()");
        sb.AppendLine("$removedDone = @()");
        sb.AppendLine("$hadOriginal = @{}");
        sb.AppendLine("$rollbackFailed = $false");
        sb.AppendLine("$alreadyApplied = $false");
        sb.AppendLine("$mutexOwned = $false");
        sb.AppendLine("$exitCode = 0");
        sb.AppendLine("function Test-SafeChild([string]$rel) {");
        sb.AppendLine("  if ([string]::IsNullOrWhiteSpace($rel)) { return $false }");
        sb.AppendLine("  $n = $rel.Replace('\\', '/')");
        sb.AppendLine("  if ($n.StartsWith('/') -or $n.Contains(':')) { return $false }");
        sb.AppendLine("  $parts = $n.Split('/', [System.StringSplitOptions]::RemoveEmptyEntries)");
        sb.AppendLine("  if ($parts.Length -eq 0 -or @($parts | Where-Object { $_ -eq '.' -or $_ -eq '..' }).Count -gt 0) { return $false }");
        sb.AppendLine("  $candidate = [System.IO.Path]::GetFullPath((Join-Path $target ($rel.Replace('/', '\\'))))");
        sb.AppendLine("  $prefix = $target.TrimEnd('\\') + '\\'");
        sb.AppendLine("  return $candidate.StartsWith($prefix, [System.StringComparison]::OrdinalIgnoreCase)");
        sb.AppendLine("}");
        sb.AppendLine("function Normalize-Version([string]$v) {");
        sb.AppendLine("  if ([string]::IsNullOrWhiteSpace($v)) { return '' }");
        sb.AppendLine("  $m = [regex]::Match($v, '\\d+(\\.\\d+){0,3}')");
        sb.AppendLine("  if (-not $m.Success) { return '' }");
        sb.AppendLine("  $parts = $m.Value.Split('.')");
        sb.AppendLine("  $nums = @(0, 0, 0, 0)");
        sb.AppendLine("  for ($i = 0; $i -lt [Math]::Min(4, $parts.Length); $i++) { $nums[$i] = [int]$parts[$i] }");
        sb.AppendLine("  return ($nums -join '.')");
        sb.AppendLine("}");
        sb.AppendLine("function Backup-Target([string]$rel) {");
        sb.AppendLine("  $dst = Join-Path $target $rel");
        sb.AppendLine("  if (-not (Test-Path -LiteralPath $dst)) { $hadOriginal[$rel] = $false; return }");
        sb.AppendLine("  $bk = Join-Path $backup $rel");
        sb.AppendLine("  $bkDir = Split-Path -Parent $bk");
        sb.AppendLine("  if ($bkDir -and -not (Test-Path -LiteralPath $bkDir)) { New-Item -ItemType Directory -Path $bkDir -Force | Out-Null }");
        sb.AppendLine("  if (-not (Test-Path -LiteralPath $bk)) { Copy-Item -LiteralPath $dst -Destination $bk -Force }");
        sb.AppendLine("  $hadOriginal[$rel] = $true");
        sb.AppendLine("}");
        sb.AppendLine("try {");
        sb.AppendLine("  $mutex = New-Object System.Threading.Mutex($false, $mutexName)");
        sb.AppendLine("  try { $mutexOwned = $mutex.WaitOne(0) } catch [System.Threading.AbandonedMutexException] { $mutexOwned = $true }");
        sb.AppendLine("  if (-not $mutexOwned) {");
        sb.AppendLine("    Write-Log 'ANOTHER UPDATE IS ALREADY RUNNING'");
        sb.AppendLine("    $exitCode = 3");
        sb.AppendLine("  } else {");
        sb.AppendLine("    Write-Log ('apply patch started ' + $baseVersion + ' -> ' + $targetVersion)");
        sb.AppendLine("    if ($shouldWait) {");
        sb.AppendLine("      for ($i = 0; $i -lt $waitAttempts; $i++) { if (-not (Get-Process -Id $waitPid -ErrorAction SilentlyContinue)) { break }; Start-Sleep -Milliseconds $waitDelayMs }");
        sb.AppendLine("      Start-Sleep -Milliseconds $settleDelayMs");
        sb.AppendLine("    }");
        sb.AppendLine("    $installedVersion = ''");
        sb.AppendLine("    try { if (Test-Path -LiteralPath $exe) { $installedVersion = Normalize-Version ([string](Get-Item -LiteralPath $exe).VersionInfo.FileVersion) } } catch { }");
        sb.AppendLine("    if ($installedVersion -and $installedVersion -eq (Normalize-Version $targetVersion)) {");
        sb.AppendLine("      $alreadyApplied = $true");
        sb.AppendLine("      Write-Log ('ALREADY AT TARGET ' + $targetVersion)");
        sb.AppendLine("    }");
        sb.AppendLine("    if (-not $alreadyApplied -and (Test-Path -LiteralPath $marker)) {");
        sb.AppendLine("      try {");
        sb.AppendLine("        $m = Get-Content -LiteralPath $marker -Raw | ConvertFrom-Json");
        sb.AppendLine("        if ((Normalize-Version ([string]$m.targetVersion)) -eq (Normalize-Version $targetVersion)) {");
        sb.AppendLine("          $alreadyApplied = $true");
        sb.AppendLine("          Write-Log ('ALREADY APPLIED ' + $targetVersion)");
        sb.AppendLine("        }");
        sb.AppendLine("      } catch { Write-Log 'MARKER UNREADABLE' }");
        sb.AppendLine("    }");
        sb.AppendLine("    if (-not $alreadyApplied) {");
        sb.AppendLine("      try {");
        sb.AppendLine("        foreach ($rel in $files) {");
        sb.AppendLine("          if (-not (Test-SafeChild $rel)) { throw \"Unsafe target path $rel\" }");
        sb.AppendLine("          $src = Join-Path $source $rel");
        sb.AppendLine("          $dst = Join-Path $target $rel");
        sb.AppendLine("          if (-not (Test-Path -LiteralPath $src)) { throw \"Patch file missing $rel\" }");
        sb.AppendLine("          $expectedHash = [string]$hashes[$rel]");
        sb.AppendLine("          if ($expectedHash) {");
        sb.AppendLine("            $actualHash = Get-Sha256 $src");
        sb.AppendLine("            if ($actualHash -ne $expectedHash) { throw \"Source hash mismatch $rel\" }");
        sb.AppendLine("          }");
        sb.AppendLine("          $dstDir = Split-Path -Parent $dst");
        sb.AppendLine("          if ($dstDir -and -not (Test-Path -LiteralPath $dstDir)) { New-Item -ItemType Directory -Path $dstDir -Force | Out-Null }");
        sb.AppendLine("          Backup-Target $rel");
        sb.AppendLine("          $copied += $rel");
        sb.AppendLine("          $ok = $false");
        sb.AppendLine("          for ($try = 0; $try -lt $retryCount -and -not $ok; $try++) {");
        sb.AppendLine("            try { Copy-Item -LiteralPath $src -Destination $dst -Force; $ok = $true } catch { Start-Sleep -Milliseconds $retryDelayMs }");
        sb.AppendLine("          }");
        sb.AppendLine("          if (-not $ok) { throw \"Could not replace $rel\" }");
        sb.AppendLine("        }");
        sb.AppendLine("        foreach ($rel in $removed) {");
        sb.AppendLine("          if (-not (Test-SafeChild $rel)) { throw \"Unsafe target path $rel\" }");
        sb.AppendLine("          $dst = Join-Path $target $rel");
        sb.AppendLine("          if (Test-Path -LiteralPath $dst) {");
        sb.AppendLine("            Backup-Target $rel");
        sb.AppendLine("            $removedDone += $rel");
        sb.AppendLine("            $ok = $false");
        sb.AppendLine("            for ($try = 0; $try -lt $retryCount -and -not $ok; $try++) {");
        sb.AppendLine("              try { Remove-Item -LiteralPath $dst -Force; $ok = $true } catch { Start-Sleep -Milliseconds $retryDelayMs }");
        sb.AppendLine("            }");
        sb.AppendLine("            if (-not $ok) { throw \"Could not remove $rel\" }");
        sb.AppendLine("          }");
        sb.AppendLine("        }");
        sb.AppendLine("        $markerObj = [ordered]@{ format = 1; baseVersion = $baseVersion; targetVersion = $targetVersion; manifestSha256 = $manifestHash; appliedAt = (Get-Date).ToString('o') }");
        sb.AppendLine("        [System.IO.File]::WriteAllText($marker, ($markerObj | ConvertTo-Json -Compress), (New-Object System.Text.UTF8Encoding($false)))");
        sb.AppendLine("        Write-Log 'OK'");
        sb.AppendLine("      } catch {");
        sb.AppendLine("        Write-Log ('ERROR ' + $_.Exception.Message + ' - rolling back')");
        sb.AppendLine("        foreach ($rel in $copied) {");
        sb.AppendLine("          $bk = Join-Path $backup $rel");
        sb.AppendLine("          $dst = Join-Path $target $rel");
        sb.AppendLine("          try {");
        sb.AppendLine("            if (Test-Path -LiteralPath $bk) {");
        sb.AppendLine("              $restored = $false");
        sb.AppendLine("              for ($try = 0; $try -lt $retryCount -and -not $restored; $try++) {");
        sb.AppendLine("                try { Copy-Item -LiteralPath $bk -Destination $dst -Force; $restored = $true } catch { Start-Sleep -Milliseconds $retryDelayMs }");
        sb.AppendLine("              }");
        sb.AppendLine("              if (-not $restored) { throw 'restore failed' }");
        sb.AppendLine("            } elseif ($hadOriginal[$rel] -eq $false) {");
        sb.AppendLine("              if (Test-Path -LiteralPath $dst) { Remove-Item -LiteralPath $dst -Force }");
        sb.AppendLine("            }");
        sb.AppendLine("          } catch { $rollbackFailed = $true; Write-Log ('ROLLBACK ERROR ' + $rel) }");
        sb.AppendLine("        }");
        sb.AppendLine("        foreach ($rel in $removedDone) {");
        sb.AppendLine("          $bk = Join-Path $backup $rel");
        sb.AppendLine("          $dst = Join-Path $target $rel");
        sb.AppendLine("          try {");
        sb.AppendLine("            if (Test-Path -LiteralPath $bk) {");
        sb.AppendLine("              $restored = $false");
        sb.AppendLine("              for ($try = 0; $try -lt $retryCount -and -not $restored; $try++) {");
        sb.AppendLine("                try { Copy-Item -LiteralPath $bk -Destination $dst -Force; $restored = $true } catch { Start-Sleep -Milliseconds $retryDelayMs }");
        sb.AppendLine("              }");
        sb.AppendLine("              if (-not $restored) { throw 'restore failed' }");
        sb.AppendLine("            }");
        sb.AppendLine("          } catch { $rollbackFailed = $true; Write-Log ('ROLLBACK ERROR ' + $rel) }");
        sb.AppendLine("        }");
        sb.AppendLine("        if ($rollbackFailed) { Write-Log 'ROLLBACK FAILED'; $exitCode = 2 } else { Write-Log 'ROLLED BACK'; $exitCode = 1 }");
        sb.AppendLine("      }");
        sb.AppendLine("    }");
        sb.AppendLine("  }");
        sb.AppendLine("} catch {");
        sb.AppendLine("  Write-Log ('FATAL ' + $_.Exception.Message)");
        sb.AppendLine("  $exitCode = 1");
        sb.AppendLine("} finally {");
        sb.AppendLine("  if ($mutexOwned -and $mutex) { try { $mutex.ReleaseMutex() } catch { } }");
        sb.AppendLine("  if ($mutex) { try { $mutex.Dispose() } catch { } }");
        sb.AppendLine("  if ($shouldRelaunch) {");
        sb.AppendLine("    Start-Sleep -Milliseconds 300");
        sb.AppendLine("    try {");
        sb.AppendLine("      if (-not $shouldWait -or -not (Get-Process -Id $waitPid -ErrorAction SilentlyContinue)) {");
        sb.AppendLine("        if (Test-Path -LiteralPath $exe) {");
        sb.AppendLine("          Start-Process -FilePath $exe -WorkingDirectory $target | Out-Null");
        sb.AppendLine("          Write-Log 'LAUNCHED'");
        sb.AppendLine("        }");
        sb.AppendLine("      }");
        sb.AppendLine("    } catch { Write-Log ('RELAUNCH ERROR ' + $_.Exception.Message) }");
        sb.AppendLine("  }");
        sb.AppendLine("}");
        sb.AppendLine("exit $exitCode");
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
