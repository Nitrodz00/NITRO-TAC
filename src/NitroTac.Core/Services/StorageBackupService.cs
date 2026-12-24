using System.Security.Cryptography;
using System.Text;
using NitroTac.Core.Models;

namespace NitroTac.Core.Services;

public sealed class StorageBackupService
{
    private const string BackupsFile = "backups.json";
    private readonly JsonStore _store;

    public StorageBackupService(JsonStore store) => _store = store;

    public List<BackupRecord> ListBackups() =>
        _store.Load(BackupsFile, () => new List<BackupRecord>());

    public void DeleteBackupRecord(string backupId, bool deleteFiles = false)
    {
        var list = ListBackups();
        var record = list.FirstOrDefault(r => r.Id == backupId);
        if (record == null)
            return;

        // Only delete a folder whose manifest still matches the hash recorded for THIS record;
        // a tampered backups.json cannot point deletion at an arbitrary folder that happens to
        // contain a manifest-named file.
        if (deleteFiles && IsSafeBackupFolder(record.BackupPath) && ManifestMatchesRecord(record))
        {
            try
            {
                Directory.Delete(record.BackupPath, recursive: true);
            }
            catch
            {
                // Locked/permission-denied files: keep the record so the user can retry later.
                return;
            }
        }

        list.Remove(record);
        _store.Save(BackupsFile, list);
    }

    private static bool ManifestMatchesRecord(BackupRecord record)
    {
        if (string.IsNullOrWhiteSpace(record.BackupPath) || string.IsNullOrWhiteSpace(record.ManifestSha256))
            return false;
        try
        {
            var manifestPath = Path.Combine(record.BackupPath, "_nitro_manifest.sha256");
            if (!File.Exists(manifestPath)) return false;
            return string.Equals(ComputeStringSha256(File.ReadAllText(manifestPath)), record.ManifestSha256,
                StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    public static bool IsSafeBackupFolder(string backupPath)
    {
        if (string.IsNullOrWhiteSpace(backupPath) || !Directory.Exists(backupPath))
            return false;
        try
        {
            var full = Path.GetFullPath(backupPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var root = Path.GetPathRoot(full)?.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (string.Equals(full, root, StringComparison.OrdinalIgnoreCase)) return false;
            if (full.Length <= 3) return false;
            // Only ever delete a folder that actually contains our backup manifest.
            return File.Exists(Path.Combine(full, "_nitro_manifest.sha256"));
        }
        catch
        {
            return false;
        }
    }

    public async Task<BackupRecord> CreateBackupAsync(
        string sourceFolder,
        string backupDestinationRoot,
        string name,
        string gameTag,
        IProgress<double>? progress = null,
        CancellationToken ct = default)
    {
        if (!Directory.Exists(sourceFolder))
            throw new DirectoryNotFoundException($"Source folder does not exist: {sourceFolder}");

        var files = Directory.EnumerateFiles(sourceFolder, "*", SearchOption.AllDirectories)
            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
            .ToList();

        long totalBytes = files.Sum(f => new FileInfo(f).Length);
        EnsureFreeDiskSpace(backupDestinationRoot, totalBytes + (10 * 1024 * 1024));

        Directory.CreateDirectory(backupDestinationRoot);
        var folderName = $"{DateTime.UtcNow:yyyyMMdd_HHmmss}_{SanitizeFileName(name)}";
        var targetRoot = Path.Combine(backupDestinationRoot, folderName);
        if (Directory.Exists(targetRoot))
            targetRoot = $"{targetRoot}_{Guid.NewGuid().ToString("N")[..8]}";
        Directory.CreateDirectory(targetRoot);

        try
        {
            var manifestBuilder = new StringBuilder();
            long copiedBytes = 0;

            foreach (var srcFile in files)
            {
                ct.ThrowIfCancellationRequested();
                var rel = Path.GetRelativePath(sourceFolder, srcFile);
                var dstFile = Path.Combine(targetRoot, rel);
                var dstDir = Path.GetDirectoryName(dstFile);
                if (!string.IsNullOrEmpty(dstDir))
                    Directory.CreateDirectory(dstDir);

                await CopyFileAsync(srcFile, dstFile, ct);
                var fileHash = ComputeSha256(dstFile);
                manifestBuilder.AppendLine($"{rel}|{new FileInfo(dstFile).Length}|{fileHash}");

                copiedBytes += new FileInfo(srcFile).Length;
                progress?.Report(totalBytes > 0 ? (copiedBytes * 100.0) / totalBytes : 100.0);
            }

            var manifestText = manifestBuilder.ToString();
            File.WriteAllText(Path.Combine(targetRoot, "_nitro_manifest.sha256"), manifestText);
            var manifestHash = ComputeStringSha256(manifestText);

            var record = new BackupRecord
            {
                Name = string.IsNullOrWhiteSpace(name) ? "Game Resource Backup" : name.Trim(),
                GameTag = gameTag,
                CreatedAt = DateTimeOffset.UtcNow,
                SourcePath = sourceFolder,
                BackupPath = targetRoot,
                FileCount = files.Count,
                TotalBytes = totalBytes,
                ManifestSha256 = manifestHash
            };

            var list = ListBackups();
            list.Insert(0, record);
            _store.Save(BackupsFile, list);
            progress?.Report(100.0);
            return record;
        }
        catch
        {
            // Never leave a half-copied backup folder (without a valid manifest) on disk.
            try { if (Directory.Exists(targetRoot)) Directory.Delete(targetRoot, recursive: true); } catch { }
            throw;
        }
    }

    public async Task<(bool Verified, int RestoredFiles, string Message)> FastImportAsync(
        BackupRecord record,
        string destinationFolder,
        IProgress<double>? progress = null,
        CancellationToken ct = default)
    {
        if (!Directory.Exists(record.BackupPath))
            return (false, 0, "Backup directory not found on disk.");

        var backupFull = Path.GetFullPath(record.BackupPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var destFull = Path.GetFullPath(destinationFolder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (string.Equals(backupFull, destFull, StringComparison.OrdinalIgnoreCase) ||
            destFull.StartsWith(backupFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
            backupFull.StartsWith(destFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            return (false, 0, "Destination folder must not overlap with the backup folder.");

        var manifestOk = VerifyBackupIntegrity(record);
        if (!manifestOk)
            return (false, 0, "Integrity check failed: backup files are missing or do not match the SHA-256 manifest.");

        var manifestPath = Path.Combine(record.BackupPath, "_nitro_manifest.sha256");
        var entries = new List<(string Rel, long Size, string Hash)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rawLine in File.ReadAllText(manifestPath).Split('\n'))
        {
            var line = rawLine.TrimEnd('\r');
            if (line.Length == 0) continue;
            var lastSep = line.LastIndexOf('|');
            var secondSep = lastSep > 0 ? line.LastIndexOf('|', lastSep - 1) : -1;
            if (secondSep <= 0 || !long.TryParse(line[(secondSep + 1)..lastSep], out var size) || size < 0)
                return (false, 0, "Backup manifest is malformed.");
            var rel = line[..secondSep];
            if (string.IsNullOrWhiteSpace(rel) || !seen.Add(rel))
                return (false, 0, "Backup manifest contains a duplicate or empty entry.");
            entries.Add((rel, size, line[(lastSep + 1)..]));
        }
        if (entries.Count != record.FileCount)
            return (false, 0, "Integrity check failed: manifest entry count does not match the backup record.");

        long totalBytes = entries.Sum(e => e.Size);
        EnsureFreeDiskSpace(destinationFolder, totalBytes + (10 * 1024 * 1024));
        Directory.CreateDirectory(destinationFolder);

        long copied = 0;
        int verified = 0;
        var backupRoot = backupFull + Path.DirectorySeparatorChar;
        var destRoot = destFull + Path.DirectorySeparatorChar;
        foreach (var (rel, size, expectedHash) in entries)
        {
            ct.ThrowIfCancellationRequested();
            var srcFile = Path.GetFullPath(Path.Combine(backupFull, rel));
            if (!srcFile.StartsWith(backupRoot, StringComparison.OrdinalIgnoreCase))
                return (false, verified, $"Backup manifest contains an unsafe path: {rel}");
            var dstFile = Path.GetFullPath(Path.Combine(destFull, rel));
            if (!dstFile.StartsWith(destRoot, StringComparison.OrdinalIgnoreCase))
                return (false, verified, $"Backup manifest contains an unsafe path: {rel}");

            var dstDir = Path.GetDirectoryName(dstFile);
            if (!string.IsNullOrEmpty(dstDir))
                Directory.CreateDirectory(dstDir);

            await CopyFileAsync(srcFile, dstFile, ct);
            var info = new FileInfo(dstFile);
            if (!info.Exists || info.Length != size ||
                !string.Equals(ComputeSha256(dstFile), expectedHash, StringComparison.OrdinalIgnoreCase))
                return (false, verified, $"Post-copy verification failed for {rel}.");

            verified++;
            copied += size;
            progress?.Report(totalBytes > 0 ? (copied * 100.0) / totalBytes : 100.0);
        }

        progress?.Report(100.0);
        return (verified == record.FileCount, verified, $"Fast-imported {verified} file(s); post-copy SHA-256 verified.");
    }

    /// <summary>
    /// Verifies the manifest hash AND every file listed in the manifest (presence, size, SHA-256).
    /// </summary>
    public static bool VerifyBackupIntegrity(BackupRecord record)
    {
        if (string.IsNullOrWhiteSpace(record.BackupPath) || !Directory.Exists(record.BackupPath))
            return false;
        var manifestPath = Path.Combine(record.BackupPath, "_nitro_manifest.sha256");
        if (!File.Exists(manifestPath))
            return false;

        try
        {
            var text = File.ReadAllText(manifestPath);
            var hash = ComputeStringSha256(text);
            if (!string.Equals(hash, record.ManifestSha256, StringComparison.OrdinalIgnoreCase))
                return false;

            var root = Path.GetFullPath(record.BackupPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var rootPrefix = root + Path.DirectorySeparatorChar;
            int lines = 0;
            foreach (var rawLine in text.Split('\n'))
            {
                var line = rawLine.TrimEnd('\r');
                if (line.Length == 0) continue;

                var lastSep = line.LastIndexOf('|');
                if (lastSep <= 0) return false;
                var secondSep = line.LastIndexOf('|', lastSep - 1);
                if (secondSep <= 0) return false;

                var rel = line[..secondSep];
                var sizeText = line[(secondSep + 1)..lastSep];
                var expectedHash = line[(lastSep + 1)..];
                if (!long.TryParse(sizeText, out var expectedSize)) return false;

                var full = Path.GetFullPath(Path.Combine(root, rel));
                if (!full.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
                    return false;
                var info = new FileInfo(full);
                if (!info.Exists || info.Length != expectedSize) return false;
                if (!string.Equals(ComputeSha256(full), expectedHash, StringComparison.OrdinalIgnoreCase))
                    return false;
                lines++;
            }
            return lines == record.FileCount;
        }
        catch
        {
            return false;
        }
    }

    private static void EnsureFreeDiskSpace(string path, long requiredBytes)
    {
        var root = Path.GetPathRoot(Path.GetFullPath(path));
        if (string.IsNullOrWhiteSpace(root))
            return;
        var drive = new DriveInfo(root);
        if (drive.IsReady && drive.AvailableFreeSpace < requiredBytes)
            throw new IOException($"Not enough free disk space on {drive.Name}. Need {requiredBytes / (1024 * 1024)} MB.");
    }

    private static async Task CopyFileAsync(string src, string dst, CancellationToken ct)
    {
        await using var sourceStream = new FileStream(src, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, true);
        await using var destStream = new FileStream(dst, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true);
        await sourceStream.CopyToAsync(destStream, ct);
    }

    private static string ComputeSha256(string filePath)
    {
        using var stream = File.OpenRead(filePath);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    private static string ComputeStringSha256(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private static string SanitizeFileName(string raw)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(raw.Select(c => invalid.Contains(c) || c == ' ' ? '_' : c).ToArray());
        return string.IsNullOrWhiteSpace(cleaned) ? "backup" : cleaned;
    }
}
