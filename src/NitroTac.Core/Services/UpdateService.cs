using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace NitroTac.Core.Services;

public sealed record UpdateAsset(string Name, string DownloadUrl, long Size, string ApiUrl = "");

public sealed class UpdatePatchInfo
{
    public string BaseVersionText { get; init; } = string.Empty;
    public Version BaseVersion { get; init; } = new(0, 0, 0, 0);
    public string TargetVersionText { get; init; } = string.Empty;
    public Version TargetVersion { get; init; } = new(0, 0, 0, 0);
    public UpdateAsset Asset { get; init; } = new(string.Empty, string.Empty, 0);
}

public sealed class UpdateReleaseInfo
{
    public string TagName { get; init; } = string.Empty;
    public Version Version { get; init; } = new(0, 0, 0, 0);
    public string VersionText { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Body { get; init; } = string.Empty;
    public string HtmlUrl { get; init; } = string.Empty;
    public DateTimeOffset? PublishedAt { get; init; }
    public UpdateAsset? Installer { get; init; }
    public UpdateAsset? Checksums { get; init; }
    public IReadOnlyList<UpdatePatchInfo> Patches { get; init; } = [];

    public UpdatePatchInfo? FindPatchFor(Version currentVersion)
    {
        var current = UpdateService.NormalizeVersion(currentVersion);
        return Patches.FirstOrDefault(p =>
            p.BaseVersion == current &&
            p.TargetVersion == UpdateService.NormalizeVersion(Version));
    }
}

public sealed class UpdateCheckResult
{
    public bool Success { get; init; }
    public UpdateReleaseInfo? Release { get; init; }
    public bool UpdateAvailable { get; init; }
    public string Error { get; init; } = string.Empty;
    public string CurrentVersionText { get; init; } = string.Empty;
    public string LatestVersionText { get; init; } = string.Empty;
}

public sealed class UpdateDownloadResult
{
    public bool Success { get; init; }
    public string FilePath { get; init; } = string.Empty;
    public string Sha256 { get; init; } = string.Empty;
    public bool IsPatch { get; init; }
    public string Error { get; init; } = string.Empty;
}

public sealed class UpdateService
{
    public const string DefaultLatestReleaseApi = "https://api.github.com/repos/Nitrodz00/NITRO-TAC/releases/latest";
    public const string TokenEnvVar = "NITRO_TAC_GITHUB_TOKEN";
    public const string ApiUrlEnvVar = "NITRO_TAC_UPDATE_API_URL";

    public static string LatestReleaseApi => Environment.GetEnvironmentVariable(ApiUrlEnvVar) is { Length: > 0 } custom
        ? custom
        : DefaultLatestReleaseApi;

    public static Version NormalizeVersion(Version version) =>
        new(Math.Max(0, version.Major), Math.Max(0, version.Minor),
            Math.Max(0, version.Build), Math.Max(0, version.Revision));

    public static string FormatVersion(Version version)
    {
        var v = NormalizeVersion(version);
        return v.Revision > 0 ? $"{v.Major}.{v.Minor}.{v.Build}.{v.Revision}" : $"{v.Major}.{v.Minor}.{v.Build}";
    }

    public static bool TryParseTagVersion(string? tag, out Version version)
    {
        version = new Version(0, 0, 0, 0);
        if (string.IsNullOrWhiteSpace(tag)) return false;
        var text = tag.Trim();
        if (text.StartsWith('v') || text.StartsWith('V')) text = text[1..];
        var suffix = text.IndexOfAny(['-', '+']);
        if (suffix >= 0) text = text[..suffix];
        var parts = text.Split('.');
        if (parts.Length is < 2 or > 4) return false;
        var numbers = new int[4];
        for (var i = 0; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i], out var n) || n < 0) return false;
            numbers[i] = n;
        }
        version = new Version(numbers[0], numbers[1], numbers[2], numbers[3]);
        return true;
    }

    public static bool IsNewer(Version current, Version latest) =>
        NormalizeVersion(latest) > NormalizeVersion(current);

    public static UpdateReleaseInfo? ParseLatestRelease(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object) return null;
        if (root.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True) return null;
        if (root.TryGetProperty("prerelease", out var pre) && pre.ValueKind == JsonValueKind.True) return null;

        var tag = root.TryGetProperty("tag_name", out var tagEl) && tagEl.ValueKind == JsonValueKind.String
            ? tagEl.GetString() ?? string.Empty
            : string.Empty;
        if (!TryParseTagVersion(tag, out var version)) return null;

        var assets = new List<UpdateAsset>();
        if (root.TryGetProperty("assets", out var assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in assetsEl.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;
                var name = item.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String
                    ? n.GetString() ?? string.Empty
                    : string.Empty;
                var url = item.TryGetProperty("browser_download_url", out var u) && u.ValueKind == JsonValueKind.String
                    ? u.GetString() ?? string.Empty
                    : string.Empty;
                var apiUrl = item.TryGetProperty("url", out var a) && a.ValueKind == JsonValueKind.String
                    ? a.GetString() ?? string.Empty
                    : string.Empty;
                long size = 0;
                if (item.TryGetProperty("size", out var s) && s.ValueKind == JsonValueKind.Number)
                    s.TryGetInt64(out size);
                if (!string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(url))
                    assets.Add(new UpdateAsset(name, url, size, apiUrl));
            }
        }

        var installer = assets.FirstOrDefault(a =>
            a.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
            a.Name.Contains("setup", StringComparison.OrdinalIgnoreCase))
            ?? assets.FirstOrDefault(a => a.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase));
        var checksums = assets.FirstOrDefault(a =>
            string.Equals(a.Name, "SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase))
            ?? assets.FirstOrDefault(a =>
                a.Name.Contains("sha256", StringComparison.OrdinalIgnoreCase) &&
                a.Name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase));

        var patches = new List<UpdatePatchInfo>();
        foreach (var asset in assets)
        {
            var match = PatchAssetRegex.Match(asset.Name);
            if (!match.Success) continue;
            if (!TryParseTagVersion(match.Groups[1].Value, out var baseVersion)) continue;
            if (!TryParseTagVersion(match.Groups[2].Value, out var targetVersion)) continue;
            patches.Add(new UpdatePatchInfo
            {
                BaseVersionText = FormatVersion(baseVersion),
                BaseVersion = NormalizeVersion(baseVersion),
                TargetVersionText = FormatVersion(targetVersion),
                TargetVersion = NormalizeVersion(targetVersion),
                Asset = asset
            });
        }

        DateTimeOffset? published = null;
        if (root.TryGetProperty("published_at", out var pubEl) && pubEl.ValueKind == JsonValueKind.String &&
            DateTimeOffset.TryParse(pubEl.GetString(), out var parsedPublished))
            published = parsedPublished;

        return new UpdateReleaseInfo
        {
            TagName = tag,
            Version = NormalizeVersion(version),
            VersionText = FormatVersion(version),
            Name = GetString(root, "name"),
            Body = GetString(root, "body"),
            HtmlUrl = GetString(root, "html_url"),
            PublishedAt = published,
            Installer = installer,
            Checksums = checksums,
            Patches = patches
        };
    }

    private static readonly Regex PatchAssetRegex = new(
        @"^NITRO_TAC_(\d+(?:\.\d+){1,3})_to_(\d+(?:\.\d+){1,3})_patch\.zip$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static UpdateCheckResult EvaluateLatest(string json, Version currentVersion)
    {
        var current = NormalizeVersion(currentVersion);
        var currentText = FormatVersion(current);
        UpdateReleaseInfo? release;
        try
        {
            release = ParseLatestRelease(json);
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult
            {
                Success = false,
                Error = "Could not parse the GitHub release response: " + ex.Message,
                CurrentVersionText = currentText
            };
        }
        if (release == null)
        {
            return new UpdateCheckResult
            {
                Success = false,
                Error = "The latest release response did not contain a valid version tag.",
                CurrentVersionText = currentText
            };
        }
        return new UpdateCheckResult
        {
            Success = true,
            Release = release,
            UpdateAvailable = IsNewer(current, release.Version),
            CurrentVersionText = currentText,
            LatestVersionText = release.VersionText
        };
    }

    public static async Task<UpdateCheckResult> CheckForUpdateAsync(Version currentVersion, CancellationToken cancellationToken = default)
    {
        var current = NormalizeVersion(currentVersion);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(TimeSpan.FromSeconds(8));
        try
        {
            using var http = CreateClient();
            using var request = new HttpRequestMessage(HttpMethod.Get, LatestReleaseApi);
            AddHeaders(request);
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cts.Token);
            if ((int)response.StatusCode == 404)
            {
                return new UpdateCheckResult
                {
                    Success = false,
                    Error = "GitHub returned 404 for the release feed. The repository or release may be private, or no release has been published yet.",
                    CurrentVersionText = FormatVersion(current)
                };
            }
            response.EnsureSuccessStatusCode();
            var json = await response.Content.ReadAsStringAsync(cts.Token);
            return EvaluateLatest(json, current);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new UpdateCheckResult
            {
                Success = false,
                Error = "Update check timed out. Check your internet connection and try again.",
                CurrentVersionText = FormatVersion(current)
            };
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult
            {
                Success = false,
                Error = ex.Message,
                CurrentVersionText = FormatVersion(current)
            };
        }
    }

    public static bool TryParseChecksum(string? sumsText, string fileName, out string sha256)
    {
        sha256 = string.Empty;
        if (string.IsNullOrWhiteSpace(sumsText) || string.IsNullOrWhiteSpace(fileName)) return false;
        var wanted = Path.GetFileName(fileName).Trim();
        foreach (var raw in sumsText.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var line = raw.Trim();
            if (line.Length < 66) continue;
            var hash = line[..64];
            if (!hash.All(Uri.IsHexDigit)) continue;
            var rest = line[64..].TrimStart(' ', '\t', '*');
            var name = Path.GetFileName(rest.Trim());
            if (!string.Equals(name, wanted, StringComparison.OrdinalIgnoreCase)) continue;
            sha256 = hash.ToLowerInvariant();
            return true;
        }
        return false;
    }

    public static Task<UpdateDownloadResult> DownloadInstallerAsync(
        UpdateReleaseInfo release,
        string targetDirectory,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (release.Installer == null)
            return Task.FromResult(new UpdateDownloadResult { Error = "This release does not include a Windows installer EXE." });
        return DownloadVerifiedAssetAsync(release, release.Installer, ".exe", "installer", targetDirectory, progress, cancellationToken);
    }

    public static Task<UpdateDownloadResult> DownloadPatchAsync(
        UpdateReleaseInfo release,
        UpdateAsset patch,
        string targetDirectory,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        return DownloadVerifiedAssetAsync(release, patch, ".zip", "incremental patch", targetDirectory, progress, cancellationToken);
    }

    private static async Task<UpdateDownloadResult> DownloadVerifiedAssetAsync(
        UpdateReleaseInfo release,
        UpdateAsset asset,
        string requiredExtension,
        string assetLabel,
        string targetDirectory,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        if (release.Checksums == null)
            return new UpdateDownloadResult { Error = "This release does not include SHA256SUMS.txt, so the " + assetLabel + " cannot be verified." };
        if (string.IsNullOrWhiteSpace(asset.DownloadUrl))
            return new UpdateDownloadResult { Error = $"The {assetLabel} asset has no download URL." };

        var safeName = Path.GetFileName(asset.Name);
        if (string.IsNullOrWhiteSpace(safeName) || !safeName.EndsWith(requiredExtension, StringComparison.OrdinalIgnoreCase) ||
            safeName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            return new UpdateDownloadResult { Error = $"The {assetLabel} asset name is invalid." };

        try
        {
            Directory.CreateDirectory(targetDirectory);
            var destPath = Path.Combine(targetDirectory, safeName);
            var partPath = destPath + ".part";

            using var http = CreateClient();
            var token = CurrentToken();
            string sumsText;
            using (var sumReq = CreateAssetRequest(release.Checksums, token))
            {
                using var sumResp = await http.SendAsync(sumReq, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                sumResp.EnsureSuccessStatusCode();
                sumsText = await sumResp.Content.ReadAsStringAsync(cancellationToken);
            }
            if (!TryParseChecksum(sumsText, safeName, out var expectedHash))
                return new UpdateDownloadResult { Error = $"SHA256SUMS.txt does not contain a valid hash for {safeName}." };

            using (var req = CreateAssetRequest(asset, token))
            {
                using var resp = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                resp.EnsureSuccessStatusCode();
                var total = resp.Content.Headers.ContentLength ?? asset.Size;
                await using var input = await resp.Content.ReadAsStreamAsync(cancellationToken);
                await using var output = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);
                var buffer = new byte[81920];
                long readTotal = 0;
                int read;
                while ((read = await input.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                    readTotal += read;
                    if (total > 0) progress?.Report(Math.Clamp((double)readTotal / total, 0, 1));
                }
            }

            string actualHash;
            await using (var fs = File.OpenRead(partPath))
            {
                actualHash = Convert.ToHexString(await SHA256.HashDataAsync(fs, cancellationToken)).ToLowerInvariant();
            }
            if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
            {
                try { File.Delete(partPath); } catch { }
                return new UpdateDownloadResult
                {
                    Error = $"SHA-256 verification failed. Expected {expectedHash}, downloaded {actualHash}."
                };
            }
            File.Move(partPath, destPath, overwrite: true);
            progress?.Report(1);
            return new UpdateDownloadResult
            {
                Success = true,
                FilePath = destPath,
                Sha256 = actualHash,
                IsPatch = string.Equals(requiredExtension, ".zip", StringComparison.OrdinalIgnoreCase)
            };
        }
        catch (OperationCanceledException)
        {
            return new UpdateDownloadResult { Error = "Update download was cancelled." };
        }
        catch (Exception ex)
        {
            return new UpdateDownloadResult { Error = "Update download failed: " + ex.Message };
        }
    }

    private static string? CurrentToken()
    {
        var token = Environment.GetEnvironmentVariable(TokenEnvVar);
        return string.IsNullOrWhiteSpace(token) ? null : token.Trim();
    }

    private static HttpClient CreateClient()
    {
        var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("NITRO-TAC-Updater/1.0");
        var token = CurrentToken();
        if (token != null)
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return http;
    }

    private static HttpRequestMessage CreateAssetRequest(UpdateAsset asset, string? token)
    {
        var useApi = token != null &&
                     Uri.TryCreate(asset.ApiUrl, UriKind.Absolute, out var apiUri) &&
                     string.Equals(apiUri.Host, "api.github.com", StringComparison.OrdinalIgnoreCase);
        if (!useApi)
        {
            var direct = new HttpRequestMessage(HttpMethod.Get, asset.DownloadUrl);
            AddHeaders(direct);
            return direct;
        }
        var request = new HttpRequestMessage(HttpMethod.Get, asset.ApiUrl);
        request.Headers.Accept.ParseAdd("application/octet-stream");
        request.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", "2022-11-28");
        return request;
    }

    private static void AddHeaders(HttpRequestMessage request)
    {
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        request.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", "2022-11-28");
    }

    private static string GetString(JsonElement root, string name) =>
        root.TryGetProperty(name, out var el) && el.ValueKind == JsonValueKind.String
            ? el.GetString() ?? string.Empty
            : string.Empty;
}
