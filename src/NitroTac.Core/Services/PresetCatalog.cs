using NitroTac.Core.Models;

namespace NitroTac.Core.Services;

public sealed record GameLaunchTarget(string Id, string DisplayName, string PackageName, string StatusTag);

/// <summary>
/// One-click mix of resolution + PUBG graphics/frame tier + emulator FPS cap.
/// Applying a quick preset never changes engine-side settings (render API, DPI, AA, GPU pref).
/// </summary>
public sealed record DisplayQuickPreset(
    string Id,
    string Name,
    int Width,
    int Height,
    string InGameQuality,
    string InGameFrameRate,
    int EmulatorFpsCap);

public static class PresetCatalog
{
    public static IReadOnlyList<DisplayQuickPreset> QuickDisplayPresets { get; } =
    [
        new("quick-competitive", "Competitive · 1080p · Smooth · 120 FPS", 1920, 1080, "Smooth", "Ultra Extreme", 120),
        new("quick-balanced", "Balanced · 1080p · HD · High", 1920, 1080, "HD", "High", 60),
        new("quick-cinematic", "Cinematic · 2K · HDR · 120 FPS", 2560, 1440, "HDR", "Ultra Extreme", 120),
        new("quick-ultra", "Ultra · 2K · Ultra HDR · 120 FPS", 2560, 1440, "Ultra HDR", "Ultra Extreme", 120)
    ];
    public static IReadOnlyList<GameLaunchTarget> GameTargets { get; } =
    [
        new("pubg-global", "PUBG Mobile (Global)", "com.tencent.ig", "Stable"),
        new("pubg-flash", "PUBG Mobile (Flash / Lite)", "com.tencent.iglite", "Experimental"),
        new("codm", "Call of Duty: Mobile", "com.activision.callofduty.shooter", "Experimental")
    ];

    public static IReadOnlyList<DisplayProfile> DisplayPresets { get; } =
    [
        new()
        {
            Id = "esports-1080p-120",
            Name = "Esports 1080p · 120 FPS",
            Width = 1920, Height = 1080, LobbyFps = 60, MatchFps = 120,
            RenderApi = RenderApi.OpenGLPlus, Quality = GraphicsQuality.Smooth,
            InGameGraphicsTarget = "Smooth",
            SceneScalePercent = 100, Dpi = 240, AntiAliasing = 0,
            FsrEnabled = false, FsrSharpnessPercent = 30, WindowsHighPerfGpu = true
        },
        new()
        {
            Id = "balanced-1080p-90",
            Name = "Balanced 1080p · 90 FPS",
            Width = 1920, Height = 1080, LobbyFps = 60, MatchFps = 90,
            RenderApi = RenderApi.OpenGLPlus, Quality = GraphicsQuality.Balanced,
            InGameGraphicsTarget = "Balanced",
            SceneScalePercent = 100, Dpi = 240, AntiAliasing = 2,
            FsrEnabled = false, FsrSharpnessPercent = 45, WindowsHighPerfGpu = true
        },
        new()
        {
            Id = "crisp-2k-120",
            Name = "Crisp 2K · 120 FPS",
            Width = 2560, Height = 1440, LobbyFps = 60, MatchFps = 120,
            RenderApi = RenderApi.OpenGLPlus, Quality = GraphicsQuality.HD,
            InGameGraphicsTarget = "HD",
            SceneScalePercent = 100, Dpi = 320, AntiAliasing = 2,
            FsrEnabled = true, FsrSharpnessPercent = 55, WindowsHighPerfGpu = true
        },
        new()
        {
            Id = "lowspec-720p-60",
            Name = "Low-Spec 720p · 60 FPS",
            Width = 1280, Height = 720, LobbyFps = 30, MatchFps = 60,
            RenderApi = RenderApi.OpenGLPlus, Quality = GraphicsQuality.Smooth,
            InGameGraphicsTarget = "Smooth",
            SceneScalePercent = 85, Dpi = 160, AntiAliasing = 0,
            FsrEnabled = false, FsrSharpnessPercent = 25, WindowsHighPerfGpu = true
        },
        new()
        {
            Id = "hdr-2k-120",
            Name = "HDR 120 FPS · 2K",
            Width = 2560, Height = 1440, LobbyFps = 60, MatchFps = 120,
            RenderApi = RenderApi.Vulkan, Quality = GraphicsQuality.HD,
            InGameGraphicsTarget = "HDR",
            InGameFrameRateTarget = "Extreme+",
            SceneScalePercent = 100, Dpi = 320, AntiAliasing = 2,
            FsrEnabled = true, FsrSharpnessPercent = 50, WindowsHighPerfGpu = true
        },
        new()
        {
            Id = "ultra-hd-4k-120",
            Name = "Ultra HD 120 FPS · 4K",
            Width = 3840, Height = 2160, LobbyFps = 60, MatchFps = 120,
            RenderApi = RenderApi.Vulkan, Quality = GraphicsQuality.HD,
            InGameGraphicsTarget = "Ultra HDR",
            InGameFrameRateTarget = "Extreme+",
            SceneScalePercent = 100, Dpi = 400, AntiAliasing = 4,
            FsrEnabled = true, FsrSharpnessPercent = 60, WindowsHighPerfGpu = true
        }
    ];

    /// <summary>
    /// Certified models use publicly documented model numbers, board names and CPU/RAM specifications.
    /// CpuCores/RamMb are the recommended emulator allocation; Physical* fields are the real device specs.
    /// </summary>
    public static IReadOnlyList<DeviceProfile> DevicePresets { get; } =
    [
        new()
        {
            Id = "redmagic-9-pro",
            Name = "REDMAGIC 9 Pro",
            Category = DeviceCategory.Phone,
            Manufacturer = "nubia",
            Model = "NX769J",
            Board = "pineapple",
            Chipset = "Snapdragon 8 Gen 3",
            PhysicalCpuCores = 8,
            PhysicalRamMb = 16384,
            SpecNote = "Global model NX769J: 6.8\" 120Hz, Snapdragon 8 Gen 3, 12/16 GB LPDDR5X.",
            CpuCores = 6,
            RamMb = 8192,
            IsPreset = true
        },
        new()
        {
            Id = "rog-phone-6",
            Name = "ASUS ROG Phone 6",
            Category = DeviceCategory.Phone,
            Manufacturer = "ASUS",
            Model = "ASUS_AI2201_D",
            Board = "taro",
            Chipset = "Snapdragon 8+ Gen 1",
            PhysicalCpuCores = 8,
            PhysicalRamMb = 16384,
            SpecNote = "ASUS_AI2201_D: 6.78\" 165Hz AMOLED, Snapdragon 8+ Gen 1, 16 GB LPDDR5.",
            CpuCores = 6,
            RamMb = 8192,
            IsPreset = true
        },
        new()
        {
            Id = "samsung-s24-ultra",
            Name = "Galaxy S24 Ultra",
            Category = DeviceCategory.Phone,
            Manufacturer = "samsung",
            Model = "SM-S928U",
            Board = "pineapple",
            Chipset = "Snapdragon 8 Gen 3 for Galaxy (US)",
            PhysicalCpuCores = 8,
            PhysicalRamMb = 12288,
            SpecNote = "SM-S928U (US carrier model): Snapdragon 8 Gen 3, 12 GB RAM. International SM-S928B uses Exynos 2400 — enter it as a custom device.",
            CpuCores = 6,
            RamMb = 8192,
            IsPreset = true
        },
        new()
        {
            Id = "oneplus-12-balanced",
            Name = "OnePlus 12",
            Category = DeviceCategory.Phone,
            Manufacturer = "OnePlus",
            Model = "CPH2581",
            Board = "pineapple",
            Chipset = "Snapdragon 8 Gen 3",
            PhysicalCpuCores = 8,
            PhysicalRamMb = 12288,
            SpecNote = "CPH2581 (EU/global): 6.82\" 120Hz LTPO, Snapdragon 8 Gen 3, 12/16 GB LPDDR5X.",
            CpuCores = 6,
            RamMb = 8192,
            IsPreset = true
        },
        new()
        {
            Id = "rog-phone-8-pro",
            Name = "ASUS ROG Phone 8 Pro",
            Category = DeviceCategory.Phone,
            Manufacturer = "ASUS",
            Model = "ASUS_AI2401_D",
            Board = "pineapple",
            Chipset = "Snapdragon 8 Gen 3",
            PhysicalCpuCores = 8,
            PhysicalRamMb = 16384,
            SpecNote = "ASUS_AI2401_D: 6.78\" 165Hz LTPO, Snapdragon 8 Gen 3, 16 GB LPDDR5X (24 GB Edition also exists).",
            CpuCores = 6,
            RamMb = 8192,
            IsPreset = true
        },
        new()
        {
            Id = "galaxy-tab-s9-ultra",
            Name = "Galaxy Tab S9 Ultra",
            Category = DeviceCategory.Tablet,
            Manufacturer = "samsung",
            Model = "SM-X910",
            Board = "kalama",
            Chipset = "Snapdragon 8 Gen 2 for Galaxy",
            PhysicalCpuCores = 8,
            PhysicalRamMb = 12288,
            SpecNote = "SM-X910 (Wi-Fi): 14.6\" 120Hz AMOLED, Snapdragon 8 Gen 2 for Galaxy, 12/16 GB RAM. Tablet aspect 16:10.",
            CpuCores = 6,
            RamMb = 8192,
            IsPreset = true
        }
    ];

    public static KeymapLayout CreateKeymapPreset(int width, int height, string name)
    {
        var ratio = height > 0 ? (double)width / height : 16.0 / 9.0;
        var isIpadOr43 = ratio < 1.55; // 4:3, 5:4, 1.43:1, 3:2
        var yShift = isIpadOr43 ? 3.5 : 0.0;
        var xInward = isIpadOr43 ? 2.0 : 0.0;

        return new()
        {
            Id = $"{width}x{height}-preset",
            Name = name,
            ResolutionWidth = width,
            ResolutionHeight = height,
            UpdatedAt = DateTimeOffset.UtcNow,
            Bindings =
            [
                new() { KeyLabel = "WASD", ActionName = "Move", XPercent = 14.5 + xInward, YPercent = 73.0 + yShift },
                new() { KeyLabel = "LMB", ActionName = "Fire", XPercent = 83.0 - xInward, YPercent = 70.0 + yShift },
                new() { KeyLabel = "RMB", ActionName = "ADS / Scope", XPercent = 91.5 - xInward, YPercent = 58.0 + yShift },
                new() { KeyLabel = "SPACE", ActionName = "Jump", XPercent = 93.0 - xInward, YPercent = 74.0 + yShift },
                new() { KeyLabel = "C", ActionName = "Crouch", XPercent = 86.5 - xInward, YPercent = 87.0 + (yShift * 0.5) },
                new() { KeyLabel = "Z", ActionName = "Prone", XPercent = 79.0 - xInward, YPercent = 88.0 + (yShift * 0.5) },
                new() { KeyLabel = "R", ActionName = "Reload", XPercent = 74.0 - xInward, YPercent = 82.0 + yShift },
                new() { KeyLabel = "TAB", ActionName = "Backpack", XPercent = 10.5 + xInward, YPercent = 88.5 + (yShift * 0.5) },
                new() { KeyLabel = "M", ActionName = "Map", XPercent = 91.5 - xInward, YPercent = 12.0 },
                new() { KeyLabel = "Q", ActionName = "Peek Left", XPercent = 24.5 + xInward, YPercent = 46.0 + yShift },
                new() { KeyLabel = "E", ActionName = "Peek Right", XPercent = 30.5 + xInward, YPercent = 46.0 + yShift },
                new() { KeyLabel = "F", ActionName = "Interact", XPercent = 66.0, YPercent = 48.0 + yShift }
            ]
        };
    }

    public static DisplayProfile RecommendDisplayProfile(double ramTotalGb, int logicalCores)
    {
        DisplayProfile ById(string id) =>
            (DisplayPresets.FirstOrDefault(p => p.Id == id) ?? DisplayPresets[0]).Clone();

        if (ramTotalGb >= 24 && logicalCores >= 12) return ById("crisp-2k-120");
        if (ramTotalGb >= 16 && logicalCores >= 8) return ById("esports-1080p-120");
        if (ramTotalGb >= 8 && logicalCores >= 4) return ById("balanced-1080p-90");
        return ById("lowspec-720p-60");
    }
}
