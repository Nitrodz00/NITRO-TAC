using NitroTac.Core.Models;

namespace NitroTac.Core.Services;

/// <summary>
/// Persisted Window (game perspective) selection. Window is independent from render resolution:
/// choosing an aspect or ready size changes the perspective canvas and the adapted keymap, while
/// resolution/clarity/frame rate remain untouched.
/// </summary>
public sealed class WindowSelection
{
    public string Mode { get; set; } = "auto"; // auto | aspect | size | manual
    public string? ProfileId { get; set; }
    public int ManualWidth { get; set; } = 1920;
    public int ManualHeight { get; set; } = 1080;

    public WindowSelection Normalize()
    {
        Mode = (Mode ?? "auto").Trim().ToLowerInvariant();
        if (Mode is not ("auto" or "aspect" or "size" or "manual")) Mode = "auto";
        ManualWidth = Math.Clamp(ManualWidth, 800, 3840);
        ManualHeight = Math.Clamp(ManualHeight, 576, 2160);
        if (Mode == "auto") ProfileId = null;
        return this;
    }

    public WindowSelection Clone() => new()
    {
        Mode = Mode,
        ProfileId = ProfileId,
        ManualWidth = ManualWidth,
        ManualHeight = ManualHeight
    };

    public string Signature()
    {
        var s = Clone().Normalize();
        return $"{s.Mode}|{s.ProfileId}|{s.ManualWidth}x{s.ManualHeight}";
    }
}

public sealed record WindowAspectCard(string Id, string Label, string ProfileId);

public sealed record WindowResolution(
    WindowSelection Selection,
    PerspectiveAspectProfile Profile,
    bool IsAuto,
    string RecommendationReason,
    bool AspectSupported,
    string Warning)
{
    public string AspectLabel => Profile.AspectLabel;
    public string Dimensions => Profile.Dimensions;
    public string GameLoopAspectText => AspectSupported
        ? $"GameLoop {GameLoopDisplayMapping.AspectLabel(Profile.GameLoopAspectId)}"
        : "No GameLoop aspect preset";
}

public sealed class WindowSelectionService
{
    public const string FileName = "window_selection.json";
    private const string Window32Id = "window-3-2";
    private static readonly PerspectiveAspectProfile Window32Profile =
        new(Window32Id, "Window 3:2", PerspectiveCategory.Normal, 1620, 1080);

    private readonly JsonStore _store;

    public WindowSelectionService(JsonStore store) => _store = store;

    public static IReadOnlyList<WindowAspectCard> AspectCards { get; } =
    [
        new("aspect-4-3", "4:3", "ipad-1440x1080"),
        new("aspect-16-10", "16:10", "ipad-1920x1200"),
        new("aspect-16-9", "16:9", "normal-1920x1080"),
        new("aspect-21-9", "21:9", "normal-2560x1080"),
        new("aspect-3-2", "3:2", Window32Id)
    ];

    public WindowSelection Load(string? appliedProfileId = null)
    {
        if (File.Exists(_store.GetPath(FileName)))
        {
            var loaded = _store.Load(FileName, () => new WindowSelection());
            loaded.Normalize();
            return loaded;
        }

        var applied = PerspectiveProfileCatalog.FindById(appliedProfileId);
        if (applied != null)
            return new WindowSelection { Mode = "size", ProfileId = applied.Id }.Normalize();
        return new WindowSelection { Mode = "auto" }.Normalize();
    }

    public void Save(WindowSelection selection)
    {
        selection.Normalize();
        _store.Save(FileName, selection);
    }

    public static PerspectiveAspectProfile? ResolveProfileById(string? profileId)
    {
        if (string.IsNullOrWhiteSpace(profileId)) return null;
        if (string.Equals(profileId, Window32Id, StringComparison.OrdinalIgnoreCase)) return Window32Profile;
        return PerspectiveProfileCatalog.FindById(profileId);
    }

    public static PerspectiveAspectProfile AutoProfileFor(DeviceProfile? device) =>
        device?.Category == DeviceCategory.Tablet
            ? PerspectiveProfileCatalog.FindById("ipad-1920x1200")!
            : PerspectiveProfileCatalog.FindById("normal-1920x1080")!;

    public static string AutoRecommendationReason(DeviceProfile? device) =>
        device?.Category == DeviceCategory.Tablet
            ? "Tablet device profile → 16:10 (iPad window)"
            : "Phone device profile → 16:9 (standard window)";

    public static WindowResolution Resolve(WindowSelection selection, DeviceProfile? device)
    {
        var s = selection.Clone().Normalize();
        PerspectiveAspectProfile profile;
        var isAuto = false;
        var reason = string.Empty;

        switch (s.Mode)
        {
            case "aspect":
            case "size":
                var resolved = ResolveProfileById(s.ProfileId);
                if (resolved == null)
                {
                    // Saved selection references a profile this build does not know: fall back honestly to Auto.
                    profile = AutoProfileFor(device);
                    isAuto = true;
                    reason = "Unknown saved window profile — " + AutoRecommendationReason(device);
                    s.Mode = "auto";
                    s.ProfileId = null;
                }
                else
                {
                    profile = resolved;
                }
                break;
            case "manual":
                profile = PerspectiveProfileCatalog.Custom(s.ManualWidth, s.ManualHeight);
                break;
            default:
                isAuto = true;
                profile = AutoProfileFor(device);
                reason = AutoRecommendationReason(device);
                s.Mode = "auto";
                s.ProfileId = null;
                break;
        }

        var supported = profile.GameLoopAspectSupported;
        var warning = supported
            ? string.Empty
            : $"{profile.Dimensions} ({profile.AspectLabel}): GameLoop has no aspect preset for this window. Aspect will NOT be changed; the 59-button keymap still adapts to {profile.Dimensions} and works.";
        return new WindowResolution(s, profile, isAuto, reason, supported, warning);
    }

    public static WindowResolution ResolveForSaved(WindowSelection selection, DeviceProfile? device) => Resolve(selection, device);
}
