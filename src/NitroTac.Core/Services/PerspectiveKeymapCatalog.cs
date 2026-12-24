using NitroTac.Core.Models;

namespace NitroTac.Core.Services;

/// <summary>
/// Builds the ready keymap layout for a perspective profile from the GL FINAL base keymap.
/// Every profile gets the full 59-binding map adapted to its canvas shape; coordinates are
/// percentages of the virtual screen, so the same map scales to 720p, 1080p, 2K, 4K, iPad and
/// ultrawide perspectives. Nothing is pushed apart: stacked keys of the base map stay stacked.
/// </summary>
public static class PerspectiveKeymapCatalog
{
    public static KeymapLayout CreateReady(PerspectiveAspectProfile profile, GameLoopKeymapImportService.ParsedKeymap template)
    {
        var points = GameLoopKeymapTransform.ExtractPoints(template.SolutionXml);
        var w = Math.Max(1, profile.Width);
        var h = Math.Max(1, profile.Height);
        var key = PerspectiveProfileCatalog.StorageKey(profile);
        var sizePct = Math.Round(Math.Clamp(Math.Sqrt((double)w * h / (1920.0 * 1080.0)), 0.80, 1.20) * 100.0, 1);

        var bindings = new List<KeyBindingPin>(points.Count);
        foreach (var point in points)
        {
            var (x, y) = GameLoopKeymapTransform.MapPoint(point.Index, point.X, point.Y, profile.Aspect);
            bindings.Add(new KeyBindingPin
            {
                Id = $"p{point.Index}",
                KeyLabel = point.KeyLabel,
                ActionName = point.ActionName,
                XPercent = Math.Round(Math.Clamp(x, 0, 1) * 100.0, 2),
                YPercent = Math.Round(Math.Clamp(y, 0, 1) * 100.0, 2),
                SizePercent = sizePct
            });
        }

        return new KeymapLayout
        {
            Id = $"ready-{key}",
            Name = $"GL FINAL · {w}×{h}",
            Perspective = "ready",
            ProfileId = key,
            ResolutionWidth = w,
            ResolutionHeight = h,
            MappingVersion = GameLoopKeymapTransform.MappingVersion,
            UpdatedAt = DateTimeOffset.UtcNow,
            Bindings = bindings
        };
    }

    /// <summary>
    /// The layout the previous mapping (MappingVersion 0/1) generated for this profile: global
    /// horizontal squeeze on narrow canvases, identity Y. Used only to rebase saved user layouts
    /// onto the calibrated mapping without losing the user's own pin edits.
    /// </summary>
    public static KeymapLayout CreateReadyLegacy(PerspectiveAspectProfile profile, GameLoopKeymapImportService.ParsedKeymap template)
    {
        var points = GameLoopKeymapTransform.ExtractPoints(template.SolutionXml);
        var w = Math.Max(1, profile.Width);
        var h = Math.Max(1, profile.Height);
        var key = PerspectiveProfileCatalog.StorageKey(profile);
        var sizePct = Math.Round(Math.Clamp(Math.Sqrt((double)w * h / (1920.0 * 1080.0)), 0.80, 1.20) * 100.0, 1);

        var bindings = new List<KeyBindingPin>(points.Count);
        foreach (var point in points)
        {
            bindings.Add(new KeyBindingPin
            {
                Id = $"p{point.Index}",
                KeyLabel = point.KeyLabel,
                ActionName = point.ActionName,
                XPercent = Math.Round(Math.Clamp(GameLoopKeymapTransform.LegacyMapX(point.X, profile.Aspect), 0, 1) * 100.0, 2),
                YPercent = Math.Round(Math.Clamp(point.Y, 0, 1) * 100.0, 2),
                SizePercent = sizePct
            });
        }

        return new KeymapLayout
        {
            Id = $"ready-{key}",
            Name = $"GL FINAL · {w}×{h}",
            Perspective = "ready",
            ProfileId = key,
            ResolutionWidth = w,
            ResolutionHeight = h,
            UpdatedAt = DateTimeOffset.UtcNow,
            Bindings = bindings
        };
    }

    public static KeymapLayout CreateReady(PerspectiveAspectProfile profile, string? baseKeymapFile = null) =>
        CreateReady(profile, GameLoopKeymapTransform.LoadTemplate(baseKeymapFile));
}
