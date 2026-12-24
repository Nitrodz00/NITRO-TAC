using System.IO;
using System.Text.RegularExpressions;
using NitroTac.Core.Models;

namespace NitroTac.Core.Services;

public sealed record GameLoopLogSnapshot(
    int? Clarity,
    int? Width,
    int? Height,
    int? Dpi,
    string? Renderer,
    int? RenderQualityLevel,
    double? ContentsScale = null,
    int? GuestQuality = null,
    double? GuestScale = null,
    int? GuestFps = null,
    int? CurrentClarityGear = null,
    int? MaxClarityGear = null);

/// <summary>
/// Read-only verification of what GameLoop actually logged for the newest emulator session.
/// Lets the tool prove the emulator layer (resolution gear, DPI, renderer, clarity and the
/// launch-injected graphics tier) was applied, without touching the game or its save files.
/// In-game HDR / Frame Rate targets live in PUBG's own save (Active.sav) and are never touched.
/// </summary>
public static class GameLoopLogVerifier
{
    private const string LogFileName = "GameLoopEmulator.log";

    private static readonly Regex ClarityRegex =
        new(@"clarity:\s*(\d+)", RegexOptions.Compiled);

    private static readonly Regex VirtualDisplayRegex =
        new(@"create virtual display by grear: pkg_name \[ com\.tencent\.ig \], width \[ (\d+) \], height \[ (\d+) \], dpi \[ (\d+) \]",
            RegexOptions.Compiled);

    private static readonly Regex RendererRegex =
        new(@"GetRenderType ret\. using ([A-Za-z]+)", RegexOptions.Compiled);

    private static readonly Regex RenderQualityRegex =
        new(@"""renderqualitylevel"":\s*""(\d+)""", RegexOptions.Compiled);

    private static readonly Regex ContentsScaleRegex =
        new(@"""contentscale"":\s*""([\d.]+)""", RegexOptions.Compiled);

    private static readonly Regex GuestInjectionRegex =
        new(@"success quality=(\d+),\s*scale=([\d.]+),\s*fps=(\d+)", RegexOptions.Compiled);

    private static readonly Regex RendererModeRegex =
        new(@"setting graphic render_mode:\s*([A-Za-z]+)", RegexOptions.Compiled);

    // Logged by MainWindow::FirstShow, e.g.: user_select_clarity is true. current clarity: "2k"  max clarity: "720p"
    private static readonly Regex CurrentClarityGearRegex =
        new(@"current clarity:\s*""([^""]+)""", RegexOptions.Compiled);

    private static readonly Regex MaxClarityGearRegex =
        new(@"max clarity:\s*""([^""]+)""", RegexOptions.Compiled);

    public static string? FindLogFile(GameLoopInstallInfo install)
    {
        if (string.IsNullOrWhiteSpace(install.RootPath)) return null;
        try
        {
            var candidates = new List<string>();
            void AddIfExists(string dir)
            {
                var file = Path.Combine(dir, LogFileName);
                if (File.Exists(file)) candidates.Add(file);
            }

            AddIfExists(Path.Combine(install.RootPath, "logs"));
            var parent = Directory.GetParent(install.RootPath)?.FullName;
            if (parent != null)
            {
                AddIfExists(Path.Combine(parent, "logs"));
                if (Directory.Exists(parent))
                {
                    foreach (var versionDir in Directory.EnumerateDirectories(parent))
                        AddIfExists(Path.Combine(versionDir, "logs"));
                }
            }

            return candidates
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(f => new FileInfo(f).LastWriteTimeUtc)
                .FirstOrDefault();
        }
        catch
        {
            return null;
        }
    }

    public static long? CaptureOffset(string? logPath)
    {
        try
        {
            return logPath != null && File.Exists(logPath) ? new FileInfo(logPath).Length : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Reads only the bytes appended after <paramref name="offset"/> (falls back to the tail if the log rotated).</summary>
    public static GameLoopLogSnapshot ParseNewContent(string logPath, long offset)
    {
        try
        {
            using var fs = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (fs.Length < offset) offset = 0;
            fs.Seek(offset, SeekOrigin.Begin);
            using var reader = new StreamReader(fs);
            var text = reader.ReadToEnd();
            return Parse(text);
        }
        catch
        {
            return Empty;
        }
    }

    public static GameLoopLogSnapshot Parse(string text)
    {
        int? LastInt(Regex regex, int group = 1)
        {
            int? value = null;
            foreach (Match m in regex.Matches(text))
                if (int.TryParse(m.Groups[group].Value, out var v)) value = v;
            return value;
        }

        string? renderer = null;
        foreach (Match m in RendererRegex.Matches(text))
            renderer = m.Groups[1].Value;
        if (renderer == null)
        {
            foreach (Match m in RendererModeRegex.Matches(text))
                renderer = m.Groups[1].Value;
        }

        int? width = null, height = null, dpi = null;
        foreach (Match m in VirtualDisplayRegex.Matches(text))
        {
            if (int.TryParse(m.Groups[1].Value, out var w)) width = w;
            if (int.TryParse(m.Groups[2].Value, out var h)) height = h;
            if (int.TryParse(m.Groups[3].Value, out var d)) dpi = d;
        }

        double? contentsScale = null;
        foreach (Match m in ContentsScaleRegex.Matches(text))
            if (double.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var cs))
                contentsScale = cs;

        int? guestQuality = null, guestFps = null;
        double? guestScale = null;
        foreach (Match m in GuestInjectionRegex.Matches(text))
        {
            if (int.TryParse(m.Groups[1].Value, out var q)) guestQuality = q;
            if (double.TryParse(m.Groups[2].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var s)) guestScale = s;
            if (int.TryParse(m.Groups[3].Value, out var f)) guestFps = f;
        }

        int? currentClarityGear = null, maxClarityGear = null;
        foreach (Match m in CurrentClarityGearRegex.Matches(text))
            currentClarityGear = ClarityGearFromLabel(m.Groups[1].Value);
        foreach (Match m in MaxClarityGearRegex.Matches(text))
            maxClarityGear = ClarityGearFromLabel(m.Groups[1].Value);

        return new GameLoopLogSnapshot(
            LastInt(ClarityRegex),
            width, height, dpi,
            renderer,
            LastInt(RenderQualityRegex),
            contentsScale,
            guestQuality,
            guestScale,
            guestFps,
            currentClarityGear,
            maxClarityGear);
    }

    private static int? ClarityGearFromLabel(string label) => label.Trim().ToLowerInvariant() switch
    {
        "4k" => 1,
        "2k" => 2,
        "1080p" => 3,
        "900p" => 4,
        "720p" => 5,
        _ => null
    };

    private static readonly GameLoopLogSnapshot Empty = new(null, null, null, null, null, null);

    private const string InGameNoteEn =
        "In-game HDR/Frame Rate targets must be confirmed inside PUBG > Settings > Graphics — GameLoop's log cannot prove them; the optional experimental Active.sav (ADB) action does not verify menu rendering either.";
    private const string InGameNoteAr =
        "إعدادات HDR/معدل الإطارات داخل اللعبة يجب تأكيدها من PUBG > Settings > Graphics — سجل GameLoop لا يثبتها، وإجراء Active.sav (ADB) التجريبي الاختياري لا يتحقق من عرض القائمة أيضاً.";

    public static async Task<string> VerifyAsync(
        GameLoopInstallInfo install,
        DisplayProfile profile,
        long? offsetBefore,
        bool rtl,
        int timeoutMs = 22000,
        string? logFileOverride = null,
        double? canvasAspect = null)
    {
        var logPath = logFileOverride ?? FindLogFile(install);
        if (logPath == null || offsetBefore == null)
        {
            return rtl
                ? $"تعذّر العثور على سجل GameLoop للتحقق التلقائي — الإعدادات كُتبت على أي حال. {InGameNoteAr}"
                : $"GameLoop log was not found for automatic verification — settings were still written. {InGameNoteEn}";
        }

        GameLoopLogSnapshot snap = Empty;
        var deadline = Environment.TickCount64 + timeoutMs;
        while (true)
        {
            snap = ParseNewContent(logPath, offsetBefore.Value);
            if (snap.Clarity != null || snap.Width != null || snap.Renderer != null) break;
            if (Environment.TickCount64 >= deadline) break;
            await Task.Delay(800);
        }

        if (snap.Clarity == null && snap.Width == null && snap.Renderer == null)
        {
            return rtl
                ? $"لم تُسجَّل جلسة محاكي جديدة بعد — قد تستغرق اللعبة وقتاً أطول للتحميل. أعد فتح Display ثم Apply للتحقق لاحقاً. {InGameNoteAr}"
                : $"No new emulator session was logged yet — the game may still be loading. Open Display and Apply again to re-check. {InGameNoteEn}";
        }

        var aspect = canvasAspect ?? GameLoopDisplayMapping.AspectRatioFor(profile.IpadViewMode);
        var expectedClarity = GameLoopDisplayMapping.ClarityForProfile(profile.ClarityGear, profile.Width, profile.Height);
        var (expectedWidth, expectedHeight) = GameLoopDisplayMapping.TargetDimensions(profile.ClarityGear, profile.Width, profile.Height, aspect);
        var expectedRenderer = profile.RenderApi switch
        {
            RenderApi.OpenGLPlus => "OpenGL",
            RenderApi.Vulkan => "Vulkan",
            _ => null
        };
        var expectedGuestQuality = GameLoopDisplayMapping.PubgRenderQuality(profile.Quality);

        var gearOk = expectedClarity == 0 || snap.Clarity == expectedClarity;
        var sizeOk = snap.Width == null || (snap.Width == expectedWidth && snap.Height == expectedHeight);
        var rendererOk = expectedRenderer == null || snap.Renderer == null ||
                         string.Equals(snap.Renderer, expectedRenderer, StringComparison.OrdinalIgnoreCase);
        var qualityOk = expectedGuestQuality == null || snap.RenderQualityLevel == null ||
                        snap.RenderQualityLevel == expectedGuestQuality;

        // GameLoop logs a desktop-derived "max clarity" hint, but it does not clamp the explicit
        // resolution/gear path (logs show clarity 2 + 4:3 -> 2560×1920 virtual display on a 1440×1080
        // desktop). Verification therefore checks the requested gear and the created virtual-display
        // size, and only mentions the desktop hint when it is lower.
        var desktopHint = string.Empty;
        if (expectedClarity is >= 1 and <= 5 && snap.MaxClarityGear is >= 1 and <= 5 && snap.MaxClarityGear.Value > expectedClarity)
        {
            var maxLabel = GameLoopDisplayMapping.ClarityGearLabel(snap.MaxClarityGear.Value, 0, 0);
            desktopHint = rtl
                ? $" ملاحظة: تلميح سطح المكتب يسجّل max clarity \"{maxLabel}\"، لكن GameLoop أنشأ الشاشة الافتراضية بالحجم المطلوب {expectedWidth}×{expectedHeight}."
                : $" Note: GameLoop's desktop hint logs max clarity \"{maxLabel}\", but it created the virtual display at the requested {expectedWidth}×{expectedHeight}.";
        }

        var notLogged = rtl ? "غير مسجّل" : "not logged";
        var displayText = snap.Width != null
            ? $"{snap.Width}x{snap.Height} @ {snap.Dpi} DPI"
            : notLogged;
        var clarityText = snap.Clarity?.ToString() ?? "?";
        var rendererText = snap.Renderer ?? notLogged;
        var qualityText = snap.RenderQualityLevel?.ToString() ?? notLogged;
        var scaleText = snap.ContentsScale?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? notLogged;
        var guestText = snap.GuestQuality != null
            ? (rtl
                ? $" حقن الضيف (PubgmLaunchLab): quality={snap.GuestQuality}, scale={snap.GuestScale}, fps={snap.GuestFps}."
                : $" Guest injection (PubgmLaunchLab): quality={snap.GuestQuality}, scale={snap.GuestScale}, fps={snap.GuestFps}.")
            : "";

        if (gearOk && sizeOk && rendererOk && qualityOk)
        {
            return rtl
                ? $"تحقق من سجل GameLoop: الشاشة {displayText} (المطلوب {expectedWidth}×{expectedHeight})، جودة الدقة (clarity) {clarityText}، المُصيّر {rendererText}، renderqualitylevel={qualityText}، contentscale={scaleText}.{guestText}{desktopHint} {InGameNoteAr}"
                : $"GameLoop log verified: display {displayText} (requested {expectedWidth}×{expectedHeight}), clarity gear {clarityText}, renderer {rendererText}, renderqualitylevel={qualityText}, contentscale={scaleText}.{guestText}{desktopHint} {InGameNoteEn}";
        }

        var expectedText = expectedClarity == 0
            ? $"{expectedWidth}x{expectedHeight}"
            : expectedClarity.ToString();
        var expectedQualityText = expectedGuestQuality?.ToString() ?? "auto";
        return rtl
            ? $"تحذير من سجل GameLoop: المتوقع clarity {expectedText}{(expectedRenderer != null ? $"/{expectedRenderer}" : "")}/quality {expectedQualityText} وشاشة {expectedWidth}×{expectedHeight} لكن GameLoop سجّل clarity {clarityText}/{rendererText}/quality {qualityText} وشاشة {displayText}. أغلق GameLoop بالكامل ثم أعد Apply. {InGameNoteAr}"
            : $"GameLoop log warning: expected clarity {expectedText}{(expectedRenderer != null ? $"/{expectedRenderer}" : "")}/quality {expectedQualityText} and display {expectedWidth}×{expectedHeight} but GameLoop logged clarity {clarityText}/{rendererText}/quality {qualityText}/display {displayText}. Close GameLoop fully and Apply again. {InGameNoteEn}";
    }
}
