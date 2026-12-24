using NitroTac.Core.Models;

namespace NitroTac.Core.Services;

public enum PerspectiveCategory
{
    Ipad = 0,
    Normal = 1,
    Competitive = 2
}

/// <summary>
/// A ready perspective profile (screen canvas shape for the keymap). Resolution and aspect ratio
/// here describe the perspective canvas only — they are independent from render resolution,
/// graphics quality and frame rate.
/// </summary>
public sealed record PerspectiveAspectProfile(
    string Id,
    string Name,
    PerspectiveCategory Category,
    int Width,
    int Height,
    bool IsCustom = false)
{
    public double Aspect => Height > 0 ? (double)Width / Height : 16.0 / 9.0;
    public string AspectLabel => FormatAspect(Aspect);
    public string Dimensions => $"{Width}×{Height}";

    /// <summary>
    /// GameLoop aspect preset that exactly matches this canvas, or null when GameLoop has no
    /// matching aspect preset. Null means keymap-only: the emulator aspect is never forced.
    /// </summary>
    public string? GameLoopAspectId => GameLoopDisplayMapping.AspectIdForRatio(Aspect);
    public bool GameLoopAspectSupported => GameLoopAspectId != null;

    public static string FormatAspect(double aspect)
    {
        foreach (var (w, h, text) in new[] { (4, 3, "4:3"), (3, 2, "3:2"), (16, 10, "16:10"), (16, 9, "16:9"), (21, 9, "21:9") })
        {
            if (Math.Abs(aspect - (double)w / h) / ((double)w / h) <= 0.02) return text;
        }
        return $"{aspect:0.00}:1";
    }
}

/// <summary>
/// Ready perspective profiles grouped in three categories (iPad / Normal / Competitive).
/// Every profile keeps its own independently saved keymap layout.
/// </summary>
public static class PerspectiveProfileCatalog
{
    public static IReadOnlyList<PerspectiveCategory> Categories { get; } =
        [PerspectiveCategory.Ipad, PerspectiveCategory.Normal, PerspectiveCategory.Competitive];

    public static IReadOnlyList<PerspectiveAspectProfile> All { get; } =
    [
        // iPad Profiles
        new("ipad-1440x1080", "iPad 1440×1080", PerspectiveCategory.Ipad, 1440, 1080),
        new("ipad-1600x1200", "iPad 1600×1200", PerspectiveCategory.Ipad, 1600, 1200),
        new("ipad-1920x1440", "iPad 1920×1440", PerspectiveCategory.Ipad, 1920, 1440),
        new("ipad-2048x1536", "iPad 2048×1536", PerspectiveCategory.Ipad, 2048, 1536),
        new("ipad-1720x1440", "iPad 1720×1440", PerspectiveCategory.Ipad, 1720, 1440),
        new("ipad-1920x1200", "iPad 1920×1200", PerspectiveCategory.Ipad, 1920, 1200),
        new("ipad-2560x1600", "iPad 2560×1600", PerspectiveCategory.Ipad, 2560, 1600),

        // Normal Profiles
        new("normal-1280x720", "Normal 1280×720", PerspectiveCategory.Normal, 1280, 720),
        new("normal-1600x900", "Normal 1600×900", PerspectiveCategory.Normal, 1600, 900),
        new("normal-1920x1080", "Normal 1920×1080", PerspectiveCategory.Normal, 1920, 1080),
        new("normal-2340x1080", "Normal 2340×1080", PerspectiveCategory.Normal, 2340, 1080),
        new("normal-2400x1080", "Normal 2400×1080", PerspectiveCategory.Normal, 2400, 1080),
        new("normal-2560x1440", "Normal 2560×1440", PerspectiveCategory.Normal, 2560, 1440),
        new("normal-2560x1080", "Normal 2560×1080", PerspectiveCategory.Normal, 2560, 1080),

        // Competitive Profiles
        new("comp-1280x960", "Competitive 1280×960", PerspectiveCategory.Competitive, 1280, 960),
        new("comp-1440x1080", "Competitive 1440×1080", PerspectiveCategory.Competitive, 1440, 1080),
        new("comp-1600x1200", "Competitive 1600×1200", PerspectiveCategory.Competitive, 1600, 1200),
        new("comp-1720x1080", "Competitive 1720×1080", PerspectiveCategory.Competitive, 1720, 1080),
        new("comp-1720x1440", "Competitive 1720×1440", PerspectiveCategory.Competitive, 1720, 1440),
        new("comp-1920x1080", "Competitive 1920×1080", PerspectiveCategory.Competitive, 1920, 1080)
    ];

    public static IEnumerable<PerspectiveAspectProfile> InCategory(PerspectiveCategory category) =>
        All.Where(p => p.Category == category);

    public static string CategoryKey(PerspectiveCategory category) => category switch
    {
        PerspectiveCategory.Ipad => "Input.CategoryIpad",
        PerspectiveCategory.Normal => "Input.CategoryNormal",
        PerspectiveCategory.Competitive => "Input.CategoryCompetitive",
        _ => "Input.CategoryNormal"
    };

    public static string CategoryTitle(PerspectiveCategory category) => category switch
    {
        PerspectiveCategory.Ipad => "iPad",
        PerspectiveCategory.Normal => "Normal",
        PerspectiveCategory.Competitive => "Competitive",
        _ => category.ToString()
    };

    public static PerspectiveAspectProfile? FindById(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        foreach (var p in All)
            if (string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase)) return p;
        if (id.StartsWith("custom-", StringComparison.OrdinalIgnoreCase))
        {
            var parts = id.Split('-', 2);
            if (parts.Length == 2)
            {
                var dims = parts[1].Split('x', 'X');
                if (dims.Length == 2 && int.TryParse(dims[0], out var w) && int.TryParse(dims[1], out var h))
                    return Custom(w, h);
            }
        }
        return null;
    }

    public static PerspectiveAspectProfile Custom(int width, int height)
    {
        var w = Math.Clamp(width, 800, 3840);
        var h = Math.Clamp(height, 576, 2160);
        return new PerspectiveAspectProfile("custom", $"Custom {w}×{h}", PerspectiveCategory.Normal, w, h, IsCustom: true);
    }

    /// <summary>
    /// Finds the canonical fixed profile matching a canvas size (Normal first, then iPad,
    /// then Competitive), or returns a custom profile with those dimensions.
    /// </summary>
    public static PerspectiveAspectProfile ForSize(int width, int height)
    {
        foreach (var category in new[] { PerspectiveCategory.Normal, PerspectiveCategory.Ipad, PerspectiveCategory.Competitive })
        {
            foreach (var p in InCategory(category))
                if (p.Width == width && p.Height == height) return p;
        }
        return Custom(width, height);
    }

    /// <summary>Stable storage/file key: fixed profiles by id, custom profiles by their own dimensions.</summary>
    public static string StorageKey(PerspectiveAspectProfile profile) =>
        profile.IsCustom ? $"custom-{profile.Width}x{profile.Height}" : profile.Id;
}

/// <summary>
/// Deterministic layout normalization used for the editable custom layouts. The ready GL FINAL
/// keymap is applied from its own XML coordinates and is never pushed apart (stacked keys such as
/// the medicine wheel are intentional), so profile layouts use <see cref="ClampPins"/> instead.
/// </summary>
public static class KeymapLayoutEngine
{
    public const double MinSizePercent = 60;
    public const double MaxSizePercent = 160;

    public static double PinWidthFraction(string? keyLabel)
    {
        var len = (keyLabel ?? string.Empty).Trim().Length;
        return len <= 1 ? 0.040 : len == 2 ? 0.046 : len == 3 ? 0.052 : 0.062;
    }

    public const double PinHeightFraction = 0.050;

    public static double EffectiveSizePercent(KeyBindingPin pin) =>
        Math.Clamp(pin.SizePercent <= 0 ? 100 : pin.SizePercent, MinSizePercent, MaxSizePercent);

    public static (double Width, double Height) PinSizePx(KeyBindingPin pin, int width, int height)
    {
        var scale = EffectiveSizePercent(pin) / 100.0;
        return (width * PinWidthFraction(pin.KeyLabel) * scale, height * PinHeightFraction * scale);
    }

    /// <summary>Pin visual size in pixels for a given editor canvas (same proportions as the virtual screen).</summary>
    public static (double Width, double Height) PinSizeForCanvas(KeyBindingPin pin, double canvasWidth, double canvasHeight)
    {
        var scale = EffectiveSizePercent(pin) / 100.0;
        return (canvasWidth * PinWidthFraction(pin.KeyLabel) * scale, canvasHeight * PinHeightFraction * scale);
    }

    /// <summary>Clamps every pin inside the canvas without moving intentional stacked keys apart.</summary>
    public static void ClampPins(KeymapLayout layout)
    {
        foreach (var pin in layout.Bindings)
        {
            pin.XPercent = Math.Round(Math.Clamp(pin.XPercent, 0.5, 99.5), 2);
            pin.YPercent = Math.Round(Math.Clamp(pin.YPercent, 0.5, 99.5), 2);
            pin.SizePercent = Math.Round(EffectiveSizePercent(pin), 1);
        }
    }

    /// <summary>
    /// Clamps all pins inside the safe area and pushes overlapping buttons apart (in pixel space so
    /// narrow/tall canvases are handled correctly). Shrinks buttons step by step only if a dense
    /// cluster cannot be separated otherwise. Deterministic for a given layout.
    /// </summary>
    public static void Normalize(KeymapLayout layout, int width, int height)
    {
        var pins = layout.Bindings;
        if (pins.Count == 0) return;

        var w = Math.Max(1, width);
        var h = Math.Max(1, height);
        var gap = Math.Max(2, h * 0.012);
        var marginX = w * 0.015;
        var marginY = h * 0.02;

        var cx = new double[pins.Count];
        var cy = new double[pins.Count];
        for (var i = 0; i < pins.Count; i++)
        {
            cx[i] = Math.Clamp(pins[i].XPercent, 0, 100) / 100.0 * w;
            cy[i] = Math.Clamp(pins[i].YPercent, 0, 100) / 100.0 * h;
            pins[i].SizePercent = EffectiveSizePercent(pins[i]);
        }

        for (var attempt = 0; attempt < 10; attempt++)
        {
            for (var iter = 0; iter < 160; iter++)
            {
                var moved = false;

                for (var i = 0; i < pins.Count; i++)
                {
                    var (pw, ph) = PinSizePx(pins[i], w, h);
                    var minX = marginX + pw / 2;
                    var maxX = w - marginX - pw / 2;
                    var minY = marginY + ph / 2;
                    var maxY = h - marginY - ph / 2;
                    var nx = maxX >= minX ? Math.Clamp(cx[i], minX, maxX) : w / 2.0;
                    var ny = maxY >= minY ? Math.Clamp(cy[i], minY, maxY) : h / 2.0;
                    if (Math.Abs(nx - cx[i]) > 0.01 || Math.Abs(ny - cy[i]) > 0.01) { cx[i] = nx; cy[i] = ny; moved = true; }
                }

                for (var i = 0; i < pins.Count; i++)
                {
                    var (w1, h1) = PinSizePx(pins[i], w, h);
                    for (var j = i + 1; j < pins.Count; j++)
                    {
                        var (w2, h2) = PinSizePx(pins[j], w, h);
                        var dx = cx[j] - cx[i];
                        var dy = cy[j] - cy[i];
                        var overlapX = (w1 + w2) / 2 + gap - Math.Abs(dx);
                        var overlapY = (h1 + h2) / 2 + gap - Math.Abs(dy);
                        if (overlapX <= 0.01 || overlapY <= 0.01) continue;

                        if (overlapX <= overlapY)
                        {
                            var dir = dx >= 0 ? 1 : -1;
                            var shift = overlapX / 2.0;
                            cx[i] -= dir * shift;
                            cx[j] += dir * shift;
                        }
                        else
                        {
                            var dir = dy >= 0 ? 1 : -1;
                            var shift = overlapY / 2.0;
                            cy[i] -= dir * shift;
                            cy[j] += dir * shift;
                        }
                        moved = true;
                    }
                }

                if (!moved) break;
            }

            if (!HasOverlap(layout, w, h))
                break;

            foreach (var pin in pins)
                pin.SizePercent = Math.Max(MinSizePercent, EffectiveSizePercent(pin) - 5);
        }

        for (var i = 0; i < pins.Count; i++)
        {
            pins[i].XPercent = Math.Round(Math.Clamp(cx[i] / w * 100.0, 0, 100), 2);
            pins[i].YPercent = Math.Round(Math.Clamp(cy[i] / h * 100.0, 0, 100), 2);
            pins[i].SizePercent = Math.Round(pins[i].SizePercent, 1);
        }
    }

    public static bool HasOverlap(KeymapLayout layout, int width, int height, double gapPx = 0)
    {
        var w = Math.Max(1, width);
        var h = Math.Max(1, height);
        var pins = layout.Bindings;
        var centers = new (double X, double Y, double W, double H)[pins.Count];
        for (var i = 0; i < pins.Count; i++)
        {
            var (pw, ph) = PinSizePx(pins[i], w, h);
            centers[i] = (pins[i].XPercent / 100.0 * w, pins[i].YPercent / 100.0 * h, pw, ph);
        }
        for (var i = 0; i < pins.Count; i++)
        {
            for (var j = i + 1; j < pins.Count; j++)
            {
                var dx = Math.Abs(centers[i].X - centers[j].X);
                var dy = Math.Abs(centers[i].Y - centers[j].Y);
                if (dx < (centers[i].W + centers[j].W) / 2 + gapPx - 0.01 &&
                    dy < (centers[i].H + centers[j].H) / 2 + gapPx - 0.01)
                    return true;
            }
        }
        return false;
    }

    public static bool AllWithinBounds(KeymapLayout layout, int width, int height)
    {
        var w = Math.Max(1, width);
        var h = Math.Max(1, height);
        foreach (var pin in layout.Bindings)
        {
            if (pin.XPercent < 0 || pin.XPercent > 100 || pin.YPercent < 0 || pin.YPercent > 100) return false;
            var (pw, ph) = PinSizePx(pin, w, h);
            var cx = pin.XPercent / 100.0 * w;
            var cy = pin.YPercent / 100.0 * h;
            if (cx - pw / 2 < -0.01 || cx + pw / 2 > w + 0.01) return false;
            if (cy - ph / 2 < -0.01 || cy + ph / 2 > h + 0.01) return false;
        }
        return true;
    }
}
