using NitroTac.Core.Models;

namespace NitroTac.Core.Services;

/// <summary>
/// Verified value mappings for GameLoop 7.x Configs.db.
/// Clarity enum (from GameLoopEmulator binary): 1=4K, 2=2K, 3=1080p, 4=900p, 5=720p, 0=default.
/// AspectRatio enum (from emulator logs): 1=21:9, 2=16:10, 3=3:2, 4=4:3, 5=16:9.
/// PUBG per-game profile: resolution 0=720P, 1=1080P, 2=2K; render_quality 0=Smooth, 1=Balanced, 2=HD (omitted = Auto).
/// </summary>
public static class GameLoopDisplayMapping
{
    public const string AspectOff = "off";
    public const string AspectIpad43 = "ipad-4-3";
    public const string AspectIpadPro11 = "ipad-pro-11";
    public const string AspectTablet1610 = "tablet-16-10";
    public const string AspectUltrawide219 = "ultrawide-21-9";

    public static readonly string[] AspectIds =
    [
        AspectOff,
        AspectIpad43,
        AspectIpadPro11,
        AspectTablet1610,
        AspectUltrawide219
    ];

    public static string NormalizeAspectId(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return AspectOff;
        var s = raw.Trim();
        if (AspectIds.Contains(s, StringComparer.OrdinalIgnoreCase)) return s.ToLowerInvariant();
        if (s.StartsWith("Off", StringComparison.OrdinalIgnoreCase)) return AspectOff;
        if (s.Contains("4:3", StringComparison.Ordinal) || s.Contains("Stretched", StringComparison.OrdinalIgnoreCase) ||
            s.Contains("Air", StringComparison.OrdinalIgnoreCase) || s.Contains("12.9", StringComparison.Ordinal) ||
            s.Contains("5:4", StringComparison.Ordinal))
            return AspectIpad43;
        if (s.Contains("1.43", StringComparison.Ordinal) || s.Contains("Pro 11", StringComparison.OrdinalIgnoreCase))
            return AspectIpadPro11;
        if (s.Contains("16:10", StringComparison.Ordinal)) return AspectTablet1610;
        if (s.Contains("21:9", StringComparison.Ordinal)) return AspectUltrawide219;
        if (s.Contains("3:2", StringComparison.Ordinal)) return AspectIpadPro11;
        return AspectOff;
    }

    public static (int AspectRatio, bool UserSelect) AspectFor(string? mode) => NormalizeAspectId(mode) switch
    {
        AspectIpad43 => (4, true),
        AspectIpadPro11 => (3, true),
        AspectTablet1610 => (2, true),
        AspectUltrawide219 => (1, true),
        _ => (5, false)
    };

    public static string AspectLabel(string? mode) => NormalizeAspectId(mode) switch
    {
        AspectIpad43 => "4:3",
        AspectIpadPro11 => "3:2",
        AspectTablet1610 => "16:10",
        AspectUltrawide219 => "21:9",
        _ => "16:9"
    };

    /// <summary>
    /// Maps a width/height aspect ratio onto one of GameLoop's supported aspect presets.
    /// Returns null when the ratio does not closely match a GameLoop preset, so an unsupported
    /// aspect is never forced onto the emulator. Exact tolerance is 2% relative.
    /// </summary>
    public static string? AspectIdForRatio(double aspect)
    {
        if (aspect <= 0) return null;
        var candidates = new (string Id, double Ratio)[]
        {
            (AspectIpad43, 4.0 / 3.0),
            (AspectIpadPro11, 3.0 / 2.0),
            (AspectTablet1610, 16.0 / 10.0),
            (AspectOff, 16.0 / 9.0),
            (AspectUltrawide219, 21.0 / 9.0)
        };
        foreach (var (id, ratio) in candidates)
        {
            if (Math.Abs(aspect - ratio) / ratio <= 0.02) return id;
        }
        return null;
    }

    /// <summary>GameLoop emulator render-gear value. 0 means "default / use custom window size".</summary>
    public static int ClarityForResolution(int width, int height) => (width, height) switch
    {
        (3840, 2160) => 1,
        (2560, 1440) => 2,
        (1920, 1080) => 3,
        (1600, 900) => 4,
        (1280, 720) => 5,
        _ => 0
    };

    public static bool IsGearResolution(int width, int height) => ClarityForResolution(width, height) > 0;

    public static int ClarityForProfile(int clarityGear, int width, int height) =>
        clarityGear is >= 1 and <= 5 ? clarityGear : ClarityForResolution(width, height);

    public static (int Width, int Height) ClarityDimensions(int clarityGear) => clarityGear switch
    {
        1 => (3840, 2160),
        2 => (2560, 1440),
        3 => (1920, 1080),
        4 => (1600, 900),
        5 => (1280, 720),
        _ => (0, 0)
    };

    public static string ClarityGearLabel(int clarityGear, int width, int height) => clarityGear switch
    {
        1 => "4K",
        2 => "2K",
        3 => "1080p",
        4 => "900p",
        5 => "720p",
        _ => "Auto (" + ClarityLabel(width, height) + ")"
    };

    public static string ClarityLabel(int width, int height) => ClarityForResolution(width, height) switch
    {
        1 => "4K",
        2 => "2K",
        3 => "1080p",
        4 => "900p",
        5 => "720p",
        _ => "Custom"
    };

    /// <summary>PUBG per-game "Gaming Resolution" value: 0=SD 720P, 1=HD 1080P, 2=Ultra HD 2K.</summary>
    public static int PubgResolutionFor(int width, int height)
    {
        if (width <= 1280 || height <= 720) return 0;
        if (width == 3840 || height == 2160) return 2;
        if (width == 2560 || height == 1440) return 2;
        if (height <= 1080) return 1;
        return 2;
    }

    public static string PubgResolutionLabel(int value) => value switch
    {
        0 => "720P",
        1 => "1080P",
        _ => "2K"
    };

    /// <summary>PUBG per-game graphics value. null = Auto (property omitted so the game decides).</summary>
    public static int? PubgRenderQuality(GraphicsQuality quality) => quality switch
    {
        GraphicsQuality.Smooth => 0,
        GraphicsQuality.Balanced => 1,
        GraphicsQuality.HD => 2,
        _ => null
    };

    public static string PubgRenderQualityLabel(int? value) => value switch
    {
        0 => "Smooth",
        1 => "Balanced",
        2 => "HD",
        _ => "Auto"
    };
}
