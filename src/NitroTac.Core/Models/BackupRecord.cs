namespace NitroTac.Core.Models;

public sealed class BackupRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..10];
    public string Name { get; set; } = "Resource Backup";
    public string GameTag { get; set; } = "PUBG Mobile Global";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public string SourcePath { get; set; } = string.Empty;
    public string BackupPath { get; set; } = string.Empty;
    public int FileCount { get; set; }
    public long TotalBytes { get; set; }
    public string ManifestSha256 { get; set; } = string.Empty;

    public string TotalSizeFormatted => TotalBytes switch
    {
        < 1024 => $"{TotalBytes} B",
        < 1024 * 1024 => $"{TotalBytes / 1024.0:F1} KB",
        < 1024L * 1024 * 1024 => $"{TotalBytes / (1024.0 * 1024.0):F1} MB",
        _ => $"{TotalBytes / (1024.0 * 1024.0 * 1024.0):F2} GB"
    };
}
