using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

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
    string Body,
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

            DateTimeOffset? published = null;
            if (DateTimeOffset.TryParse(GetString(item, "published_at"), CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var publishedValue))
                published = publishedValue;

            var body = GetString(item, "body");
            if (!HasDocumentedContent(body)) continue;
            if (parsed > latestParsed) latestParsed = parsed;

            entries.Add(new VersionReleaseEntry(
                tag,
                UpdateService.FormatVersion(parsed),
                parsed,
                published,
                body,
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

    public static VersionUpdateDetails ParseDetails(string? body, bool isRtl = false)
    {
        body ??= string.Empty;
        var newFeatures = new List<string>();
        var improvements = new List<string>();
        var bugFixes = new List<string>();
        var security = new List<string>();
        var performance = new List<string>();

        var section = string.Empty;
        foreach (var raw in GetLanguageLines(body, isRtl))
        {
            var line = raw.Trim();
            if (line.StartsWith('#'))
            {
                var heading = line.TrimStart('#', ' ').Trim();
                var normalized = NormalizeHeading(heading);
                if (TryGetCategory(normalized, out var category))
                    section = category;
                else if (IsNonContentHeading(normalized) || line.StartsWith("##", StringComparison.Ordinal))
                    section = string.Empty;
                continue;
            }

            if (string.IsNullOrWhiteSpace(line) || line.StartsWith('|') || line.StartsWith("---") ||
                string.IsNullOrEmpty(section) || IsNoChangeStatement(line))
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

    public static string ExtractSummary(string? body, bool isRtl = false)
    {
        if (string.IsNullOrWhiteSpace(body)) return string.Empty;
        var section = string.Empty;
        foreach (var raw in GetLanguageLines(body, isRtl))
        {
            var line = raw.Trim();
            if (line.StartsWith('#'))
            {
                var normalized = NormalizeHeading(line.TrimStart('#', ' ').Trim());
                if (normalized is "summary")
                    section = "summary";
                else if (section == "summary" && (IsNonContentHeading(normalized) ||
                                                   TryGetCategory(normalized, out _)))
                    section = string.Empty;
                else if (line.StartsWith("##", StringComparison.Ordinal))
                    section = string.Empty;
                continue;
            }
            if (section == "summary")
            {
                var item = CleanMarkdownItem(line);
                if (!string.IsNullOrWhiteSpace(item) && !IsNoChangeStatement(item)) return item;
            }
        }

        section = string.Empty;
        foreach (var raw in GetLanguageLines(body, isRtl))
        {
            var line = raw.Trim();
            if (line.StartsWith('#'))
            {
                var normalized = NormalizeHeading(line.TrimStart('#', ' ').Trim());
                section = TryGetCategory(normalized, out var category) && category == "newfeatures"
                    ? "newfeatures"
                    : IsNonContentHeading(normalized) || line.StartsWith("##", StringComparison.Ordinal)
                        ? string.Empty
                        : section;
                continue;
            }

            if (section == "newfeatures" && !string.IsNullOrWhiteSpace(line) &&
                !IsListItem(line) && !line.StartsWith('|') && !IsNoChangeStatement(line))
                return CleanMarkdownItem(line);
        }
        return string.Empty;
    }

    public static bool HasDocumentedContent(string? body)
    {
        if (string.IsNullOrWhiteSpace(body)) return false;
        foreach (var isRtl in new[] { false, true })
        {
            var summary = ExtractSummary(body, isRtl);
            var details = ParseDetails(body, isRtl);
            if (!string.IsNullOrWhiteSpace(summary) ||
                details.NewFeatures.Count + details.Improvements.Count + details.BugFixes.Count +
                details.Security.Count + details.Performance.Count > 0)
                return true;
        }
        return false;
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
        value = Regex.Replace(value, @"^(?:[-*+]|\d+[.)])\s+", string.Empty);
        value = value.Replace("**", string.Empty).Replace("`", string.Empty);
        return value.Trim();
    }

    private static bool IsListItem(string line) =>
        Regex.IsMatch(line.Trim(), @"^(?:[-*+]|\d+[.)])\s+");

    private static string[] GetLanguageLines(string body, bool isRtl)
    {
        var lines = body.Replace("\r\n", "\n").Split('\n');
        var hasLanguageSections = lines.Any(line =>
            line.TrimStart().StartsWith('#') &&
            IsLanguageHeading(NormalizeHeading(line.TrimStart('#', ' ').Trim())));
        if (!hasLanguageSections) return lines;

        var target = isRtl ? "arabic" : "english";
        var inTarget = false;
        var selected = new List<string>();
        foreach (var line in lines)
        {
            var trimmed = line.TrimStart();
            if (trimmed.StartsWith('#'))
            {
                var normalized = NormalizeHeading(trimmed.TrimStart('#', ' ').Trim());
                if (IsArabicHeading(normalized))
                {
                    inTarget = target == "arabic";
                    continue;
                }
                if (IsEnglishHeading(normalized))
                {
                    inTarget = target == "english";
                    continue;
                }
            }
            if (inTarget) selected.Add(line);
        }
        return selected.ToArray();
    }

    private static bool IsLanguageHeading(string heading) => IsArabicHeading(heading) || IsEnglishHeading(heading);
    private static bool IsArabicHeading(string heading) => heading is "arabic" or "العربية" or "عربي";
    private static bool IsEnglishHeading(string heading) =>
        heading is "english" or "الانجليزية" or "الإنجليزية" or "انجليزي";

    private static bool TryGetCategory(string heading, out string category)
    {
        if (heading is "newfeatures" or "whatsnew" or "new" or "features" or "مانجديد" or "ماالجديد" or
            "المستجدات" or "ابرزالاضافات" or "الميزاتالجديدة" or "ميزاتجديدة" or "الجديد")
        {
            category = "newfeatures";
            return true;
        }
        if ((heading.Contains("bug") && heading.Contains("fix")) ||
            heading.Contains("اصلاح") || heading.Contains("إصلاح") || heading.Contains("معالجة"))
        {
            category = "bugfixes";
            return true;
        }
        if (heading.Contains("security") || heading.Contains("امن") || heading.Contains("أمن") ||
            heading.Contains("الأمن") || heading.Contains("الامان") || heading.Contains("الأمان"))
        {
            category = "security";
            return true;
        }
        if (heading.Contains("performance") || heading.Contains("الاداء") ||
            heading.Contains("الأداء") || heading.Contains("اداء"))
        {
            category = "performance";
            return true;
        }
        if (heading.Contains("improvement") || heading.Contains("تحسين") || heading.Contains("التغييرات"))
        {
            category = "improvements";
            return true;
        }
        category = string.Empty;
        return false;
    }

    private static bool IsNonContentHeading(string heading) =>
        heading is "summary" or "ملخص" or "الملخص" or "verification" or "tests" or "testing" or
            "التحقق" or "الاختبارات" or "الاختبار" or "ملاحظاتمهمة" or "importantnotes" or
            "download" or "downloads" or "التنزيل" or "التنزيلات" or "knownlimits" or
            "الحدودالمعروفة" or "التوافقوالاختبار" or "التفاصيلالتقنية" ||
        heading.StartsWith("verification", StringComparison.Ordinal) ||
        heading.StartsWith("tests", StringComparison.Ordinal) ||
        heading.StartsWith("testing", StringComparison.Ordinal) ||
        heading.StartsWith("التحقق", StringComparison.Ordinal) ||
        heading.StartsWith("الاختبارات", StringComparison.Ordinal);

    private static bool IsNoChangeStatement(string value)
    {
        var normalized = NormalizeHeading(value.TrimStart('-', '*', '+', ' '));
        return (normalized.StartsWith("no", StringComparison.Ordinal) &&
                (normalized.Contains("change") || normalized.Contains("fix") || normalized.Contains("document"))) ||
               (normalized.StartsWith("لا", StringComparison.Ordinal) &&
                (normalized.Contains("تغيير") || normalized.Contains("تحديث") ||
                 normalized.Contains("اصلاح") || normalized.Contains("إصلاح"))) ||
               normalized.Contains("غيرموثق") || normalized.Contains("لاتوجدمعلومات");
    }

    private static string NormalizeHeading(string heading)
    {
        var normalized = new StringBuilder();
        foreach (var c in heading.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(c)) normalized.Append(c);
        }
        var text = normalized.ToString();
        if (text.StartsWith("whatsnew", StringComparison.Ordinal) ||
            text.StartsWith("whatnew", StringComparison.Ordinal) ||
            text.StartsWith("whatisnew", StringComparison.Ordinal) ||
            text.StartsWith("newfeatures", StringComparison.Ordinal) ||
            text is "new" or "features" or "مانجديد" or "ماتجددهذاالتحديث" or "ابرزالاضافات" ||
            text.StartsWith("ماالجديد", StringComparison.Ordinal))
            return "whatsnew";
        if (text is "summary" or "ملخص" or "الملخص") return "summary";
        if (text.Contains("bug") && text.Contains("fix")) return "bugfixes";
        if (text.Contains("security") || text is "امن" or "الامن" or "الامان") return text;
        if (text.Contains("performance") || text is "الاداء" or "اداء") return text;
        if (text.Contains("improvement") || text is "تحسين" or "تحسينات" or "التغييرات") return text;
        if (text.Contains("verification") || text.Contains("testing") || text is "التحقق" or "الاختبارات" or "الاختبار")
            return "verification";
        if (text.Contains("download") || text.Contains("تنزيل")) return "download";
        if (text.Contains("importantnotes") || text is "ملاحظاتمهمة") return "importantnotes";
        if (text.Contains("knownlimits") || text is "الحدودالمعروفة") return "knownlimits";
        if (text.Contains("technicaldetails") || text is "التفاصيلالتقنية") return "technicaldetails";
        if (text.Contains("changelog")) return "changelog";
        return text;
    }

    private static string GetString(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;
}
