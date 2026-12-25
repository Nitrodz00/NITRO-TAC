using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace NitroTac.Core.Services;

public sealed record VersionUpdateDetails(
    IReadOnlyList<string> NewFeatures,
    IReadOnlyList<string> Improvements,
    IReadOnlyList<string> BugFixes,
    IReadOnlyList<string> Security,
    IReadOnlyList<string> Performance);

public sealed record VersionReleaseEntry(
    string Tag,
    string Version,
    Version? ParsedVersion,
    DateTimeOffset? PublishedAt,
    string Summary,
    VersionUpdateDetails Details,
    bool IsCurrent,
    bool IsLatest,
    string HtmlUrl);

public sealed class VersionUpdatesService
{
    public const string ReleasesApiUrl = "https://api.github.com/repos/Nitrodz00/NITRO-TAC/releases?per_page=100";

    public static async Task<IReadOnlyList<VersionReleaseEntry>> LoadAsync(
        Version currentVersion,
        CancellationToken cancellationToken = default)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("NITRO-TAC-Version-Updates/1.0");
        http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");

        using var response = await http.GetAsync(ReleasesApiUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

        var current = UpdateService.NormalizeVersion(currentVersion);
        var entries = new List<VersionReleaseEntry>();
        var latestParsed = new Version(0, 0, 0, 0);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Array) return entries;

        foreach (var item in root.EnumerateArray())
        {
            if (item.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True) continue;
            if (item.TryGetProperty("prerelease", out var prerelease) && prerelease.ValueKind == JsonValueKind.True) continue;

            var tag = GetString(item, "tag_name");
            if (!UpdateService.TryParseTagVersion(tag, out var parsed)) continue;
            parsed = UpdateService.NormalizeVersion(parsed);

            if (parsed > latestParsed) latestParsed = parsed;

            DateTimeOffset? published = null;
            if (DateTimeOffset.TryParse(GetString(item, "published_at"), CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var publishedValue))
                published = publishedValue;

            var body = GetString(item, "body");
            var details = ParseDetails(body);
            var summary = ExtractSummary(body);
            entries.Add(new VersionReleaseEntry(
                tag,
                UpdateService.FormatVersion(parsed),
                parsed,
                published,
                summary,
                details,
                parsed == current,
                parsed == current,
                GetString(item, "html_url")));
        }

        entries = entries
            .OrderByDescending(e => e.ParsedVersion ?? new Version(0, 0, 0, 0))
            .ThenByDescending(e => e.PublishedAt ?? DateTimeOffset.MinValue)
            .ToList();

        return entries.Select(e => e with
        {
            IsLatest = e.ParsedVersion == latestParsed
        }).ToList();
    }

    public static VersionUpdateDetails ParseDetails(string? body)
    {
        body ??= string.Empty;
        var newFeatures = new List<string>();
        var improvements = new List<string>();
        var bugFixes = new List<string>();
        var security = new List<string>();
        var performance = new List<string>();

        var section = string.Empty;
        foreach (var raw in body.Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith('#'))
            {
                var heading = line.TrimStart('#', ' ').Trim();
                section = NormalizeHeading(heading);
                continue;
            }

            if (string.IsNullOrWhiteSpace(line) || line.StartsWith('|') || line.StartsWith("---"))
                continue;

            var item = CleanMarkdownItem(line);
            if (string.IsNullOrWhiteSpace(item)) continue;

            switch (section)
            {
                case "newfeatures":
                case "whatsnew":
                    newFeatures.Add(item);
                    break;
                case "bugfixes":
                    bugFixes.Add(item);
                    break;
                case "security":
                    security.Add(item);
                    break;
                case "performance":
                    performance.Add(item);
                    break;
                case "improvements":
                case "changelog":
                    improvements.Add(item);
                    break;
            }
        }

        return new VersionUpdateDetails(
            Distinct(newFeatures),
            Distinct(improvements),
            Distinct(bugFixes),
            Distinct(security),
            Distinct(performance));
    }

    private static string ExtractSummary(string body)
    {
        if (string.IsNullOrWhiteSpace(body)) return string.Empty;
        var section = string.Empty;
        foreach (var raw in body.Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith('#'))
            {
                section = NormalizeHeading(line.TrimStart('#', ' ').Trim());
                continue;
            }
            if (section is "summary" or "ملخص")
            {
                var item = CleanMarkdownItem(line);
                if (!string.IsNullOrWhiteSpace(item)) return item;
            }
        }
        return string.Empty;
    }

    private static List<string> Distinct(IEnumerable<string> items)
    {
        var result = new List<string>();
        foreach (var item in items)
        {
            if (!result.Contains(item, StringComparer.OrdinalIgnoreCase))
                result.Add(item);
        }
        return result;
    }

    private static string CleanMarkdownItem(string line)
    {
        var value = line.Trim();
        while (value.StartsWith("- ") || value.StartsWith("* ") ||
               value.StartsWith("+ ") || value.StartsWith("1. ") ||
               value.StartsWith("2. ") || value.StartsWith("3. ") ||
               value.StartsWith("4. ") || value.StartsWith("5. "))
        {
            var index = value.IndexOf(' ');
            if (index < 0) break;
            value = value[(index + 1)..].Trim();
        }
        value = value.Replace("**", string.Empty).Replace("`", string.Empty);
        return value.Trim();
    }

    private static string NormalizeHeading(string heading)
    {
        var normalized = new StringBuilder();
        foreach (var c in heading.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(c)) normalized.Append(c);
        }
        var text = normalized.ToString();
        if (text is "whatnew" or "whatsnew" or "newfeatures" or "new" or "مانجديد" or "ماتجددهذاالتحديث")
            return "whatsnew";
        if (text.Contains("bug") && text.Contains("fix")) return "bugfixes";
        if (text.Contains("security") || text.Contains("am") || text.Contains("امن")) return "security";
        if (text.Contains("performance") || text.Contains("ada") || text.Contains("اداء")) return "performance";
        if (text.Contains("improvement") || text.Contains("تحسين")) return "improvements";
        if (text.Contains("changelog") || text.Contains("changelogdetails")) return "changelog";
        if (text.Contains("summary") || text.Contains("ملخص")) return "summary";
        return text;
    }

    private static string GetString(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;
}
