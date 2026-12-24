using NitroTac.Core.Services;

namespace NitroTac.Core.Models;

public enum RenderApi
{
    Auto = 0,
    OpenGLPlus = 1,
    /// <summary>Legacy value (GameLoop 7 has no DirectX renderer); Normalize migrates it to OpenGLPlus.</summary>
    DirectXPlus = 2,
    Vulkan = 3
}

/// <summary>
/// Emulator-side graphics profile written to GameLoop's PUBG per-game profile.
/// Values 0..2 match older saved profiles; Auto = 5 so old files keep their meaning.
/// HDR / Ultra HD are in-game PUBG settings and are tracked only as a user target.
/// </summary>
public enum GraphicsQuality
{
    Smooth = 0,
    Balanced = 1,
    HD = 2,
    Auto = 5
}

public sealed class DisplayProfile
{
    /// <summary>Bumped when preset semantics change; older saved profiles are rehydrated from PresetCatalog.</summary>
    public const int CurrentSchemaVersion = 2;

    public int SchemaVersion { get; set; }
    public string Id { get; set; } = "balanced-1080p";
    public string Name { get; set; } = "Balanced 1080p · 90 FPS";
    public int Width { get; set; } = 1920;
    public int Height { get; set; } = 1080;

    /// <summary>Aspect ratio / perspective only (off, ipad-4-3, ipad-pro-11, tablet-16-10, ultrawide-21-9).</summary>
    public string IpadViewMode { get; set; } = GameLoopDisplayMapping.AspectOff;

    public int LobbyFps { get; set; } = 60;
    public int MatchFps { get; set; } = 120;
    public string LobbyGraphics { get; set; } = "Smooth";
    public string MatchGraphics { get; set; } = "Smooth";
    public RenderApi RenderApi { get; set; } = RenderApi.Auto;
    public GraphicsQuality Quality { get; set; } = GraphicsQuality.Balanced;

    /// <summary>GameLoop "Quality" clarity gear: 0 = Auto (derive from Width/Height), 1 = 4K, 2 = 2K, 3 = 1080p, 4 = 900p, 5 = 720p.</summary>
    public int ClarityGear { get; set; }

    /// <summary>PUBG in-game look the user wants (matches PUBG → Settings → Graphics → Combat). Guidance only — never written to game files.</summary>
    public string InGameGraphicsTarget { get; set; } = "Auto";

    /// <summary>PUBG in-game Frame Rate Settings label (Power Saving … Ultra Extreme). Guidance only — never written to game files.</summary>
    public string InGameFrameRateTarget { get; set; } = "Auto";

    /// <summary>PUBG in-game Lobby quality target; Auto falls back to the Match target.</summary>
    public string InGameLobbyGraphicsTarget { get; set; } = "Auto";

    /// <summary>PUBG in-game Lobby frame-rate target; Auto falls back to the Match target.</summary>
    public string InGameLobbyFrameRateTarget { get; set; } = "Auto";

    public string EffectiveLobbyGraphicsTarget =>
        NormalizeInGameTarget(string.Equals(InGameLobbyGraphicsTarget, "Auto", StringComparison.OrdinalIgnoreCase)
            ? InGameGraphicsTarget
            : InGameLobbyGraphicsTarget);

    public string EffectiveLobbyFrameRateTarget =>
        NormalizeInGameFrameRateTarget(string.Equals(InGameLobbyFrameRateTarget, "Auto", StringComparison.OrdinalIgnoreCase)
            ? InGameFrameRateTarget
            : InGameLobbyFrameRateTarget);

    /// <summary>
    /// Changes the graphics tier only (emulator graphics profile + PUBG match/lobby quality targets).
    /// Resolution (Width/Height) and frame rate are never touched here.
    /// </summary>
    public void SetGraphicsTier(string? canonicalTarget)
    {
        var tier = NormalizeInGameTarget(canonicalTarget);
        if (tier == "Auto") return;
        InGameGraphicsTarget = tier;
        InGameLobbyGraphicsTarget = tier;
        Quality = tier switch
        {
            "Smooth" or "Super Smooth" => GraphicsQuality.Smooth,
            "Balanced" => GraphicsQuality.Balanced,
            _ => GraphicsQuality.HD
        };
    }

    /// <summary>Changes only GameLoop's emulator per-game profile; PUBG in-game targets are untouched.</summary>
    public void SetEmulatorQuality(GraphicsQuality quality)
    {
        if (Enum.IsDefined(quality)) Quality = quality;
    }

    /// <summary>Changes the frame-rate tier only (match + lobby). Resolution and graphics are untouched.</summary>
    public void SetFrameTier(string? canonicalTarget)
    {
        var tier = NormalizeInGameFrameRateTarget(canonicalTarget);
        if (tier == "Auto") return;
        InGameFrameRateTarget = tier;
        InGameLobbyFrameRateTarget = tier;
    }

    /// <summary>
    /// Applies a quick preset: resolution + emulator graphics profile + PUBG match/lobby quality and
    /// frame-rate targets. Engine-side settings (render API, DPI, anti-aliasing, GPU preference,
    /// overlay) are left exactly as the user configured them.
    /// </summary>
    public void ApplyQuickPreset(DisplayQuickPreset preset)
    {
        Id = preset.Id;
        Name = preset.Name;
        Width = preset.Width;
        Height = preset.Height;
        MatchFps = preset.EmulatorFpsCap;
        ClarityGear = 0;
        SetGraphicsTier(preset.InGameQuality);
        SetFrameTier(preset.InGameFrameRate);
    }

    public static readonly string[] InGameGraphicsOptions =
        ["Auto", "Super Smooth", "Smooth", "Balanced", "HD", "HDR", "Ultra HDR", "Extreme HDR"];

    public const string ExtremeHdrTarget = "Extreme HDR";

    /// <summary>Manual clarity gears 4K (1) and 2K (2) are temporarily locked until in-game application is reliable.</summary>
    public static bool IsClarityGearComingSoon(int clarityGear) => clarityGear is 1 or 2;

    public static bool IsInGameQualityComingSoon(string? target) =>
        string.Equals(NormalizeInGameTarget(target), ExtremeHdrTarget, StringComparison.Ordinal);

    /// <summary>Resets temporarily locked selections to safe defaults; returns true when anything changed.</summary>
    public bool SanitizeComingSoonSelections()
    {
        var changed = false;
        if (IsClarityGearComingSoon(ClarityGear))
        {
            ClarityGear = 0;
            changed = true;
        }
        if (IsInGameQualityComingSoon(InGameGraphicsTarget))
        {
            InGameGraphicsTarget = "Auto";
            changed = true;
        }
        if (IsInGameQualityComingSoon(InGameLobbyGraphicsTarget))
        {
            InGameLobbyGraphicsTarget = "Auto";
            changed = true;
        }
        return changed;
    }

    public static readonly string[] InGameFrameRateOptions =
        ["Auto", "Power Saving", "Medium", "High", "Ultra", "Extreme", "Extreme+", "Ultra Extreme"];

    public int SceneScalePercent { get; set; } = 100;
    public int Dpi { get; set; } = 240;
    public int AntiAliasing { get; set; } = 2; // 0, 2, 4
    public bool FsrEnabled { get; set; }
    public int FsrSharpnessPercent { get; set; } = 45;
    public int ContrastPercent { get; set; } = 50;
    public int SaturationPercent { get; set; } = 50;
    public bool OverlayEnabled { get; set; } = true;
    public bool WindowsHighPerfGpu { get; set; } = true;
    public bool RenderOptimizeEnabled { get; set; } = true;
    public bool LocalShaderCacheEnabled { get; set; } = true;
    public bool DisableFullscreenOptimizations { get; set; } = true;

    public string LobbyFpsLabel => $"{LobbyFps} FPS";
    public string MatchFpsLabel => $"{MatchFps} FPS";

    public DisplayProfile Clone() => new()
    {
        SchemaVersion = SchemaVersion,
        Id = Id,
        Name = Name,
        Width = Width,
        Height = Height,
        IpadViewMode = IpadViewMode,
        LobbyFps = LobbyFps,
        MatchFps = MatchFps,
        LobbyGraphics = LobbyGraphics,
        MatchGraphics = MatchGraphics,
        RenderApi = RenderApi,
        Quality = Quality,
        ClarityGear = ClarityGear,
        InGameGraphicsTarget = InGameGraphicsTarget,
        InGameFrameRateTarget = InGameFrameRateTarget,
        InGameLobbyGraphicsTarget = InGameLobbyGraphicsTarget,
        InGameLobbyFrameRateTarget = InGameLobbyFrameRateTarget,
        SceneScalePercent = SceneScalePercent,
        Dpi = Dpi,
        AntiAliasing = AntiAliasing,
        FsrEnabled = FsrEnabled,
        FsrSharpnessPercent = FsrSharpnessPercent,
        ContrastPercent = ContrastPercent,
        SaturationPercent = SaturationPercent,
        OverlayEnabled = OverlayEnabled,
        WindowsHighPerfGpu = WindowsHighPerfGpu,
        RenderOptimizeEnabled = RenderOptimizeEnabled,
        LocalShaderCacheEnabled = LocalShaderCacheEnabled,
        DisableFullscreenOptimizations = DisableFullscreenOptimizations
    };

    public void Normalize()
    {
        SchemaVersion = CurrentSchemaVersion;
        Width = Math.Clamp(Width, 800, 3840);
        Height = Math.Clamp(Height, 576, 2160);
        IpadViewMode = GameLoopDisplayMapping.NormalizeAspectId(IpadViewMode);
        LobbyFps = LobbyFps is 30 or 45 or 60 or 90 or 120 ? LobbyFps : 60;
        MatchFps = MatchFps is 30 or 60 or 90 or 120 ? MatchFps : 90;
        if (RenderApi == RenderApi.DirectXPlus || !Enum.IsDefined(RenderApi)) RenderApi = RenderApi.OpenGLPlus;
        if (!Enum.IsDefined(Quality)) Quality = GraphicsQuality.HD;
        if (ClarityGear is < 0 or > 5) ClarityGear = 0;
        InGameGraphicsTarget = NormalizeInGameTarget(InGameGraphicsTarget);
        InGameFrameRateTarget = NormalizeInGameFrameRateTarget(InGameFrameRateTarget);
        InGameLobbyGraphicsTarget = NormalizeInGameTarget(InGameLobbyGraphicsTarget);
        InGameLobbyFrameRateTarget = NormalizeInGameFrameRateTarget(InGameLobbyFrameRateTarget);
        SceneScalePercent = Math.Clamp(SceneScalePercent, 50, 150);
        Dpi = Math.Clamp(Dpi, 120, 480);
        AntiAliasing = AntiAliasing is 0 or 2 or 4 ? AntiAliasing : 2;
        FsrSharpnessPercent = Math.Clamp(FsrSharpnessPercent, 0, 100);
        ContrastPercent = Math.Clamp(ContrastPercent, 0, 100);
        SaturationPercent = Math.Clamp(SaturationPercent, 0, 100);
    }

    public static string NormalizeInGameTarget(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "Auto";
        var v = raw.Trim();
        foreach (var option in InGameGraphicsOptions)
            if (string.Equals(option, v, StringComparison.OrdinalIgnoreCase)) return option;
        if (string.Equals(v, "Ultra HD", StringComparison.OrdinalIgnoreCase)) return "Ultra HDR";
        return "Auto";
    }

    public static string NormalizeInGameFrameRateTarget(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "Auto";
        var v = raw.Trim();
        foreach (var option in InGameFrameRateOptions)
            if (string.Equals(option, v, StringComparison.OrdinalIgnoreCase)) return option;
        return "Auto";
    }

    public static bool IsHighTierInGameTarget(string? target) =>
        NormalizeInGameTarget(target) is "HDR" or "Ultra HDR" or "Extreme HDR";
}
