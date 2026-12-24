using System.Text.RegularExpressions;
using Microsoft.Win32;
using NitroTac.Core.Models;

namespace NitroTac.Core.Services;

/// <summary>
/// One real "Gaming Resolution" option from GameLoop's Game settings → PUBG MOBILE screen.
/// Resolution is pixel density only; aspect/perspective is controlled separately by the Window section.
/// </summary>
public sealed record GameLoopResolutionOption(int PubgResolution, string Code, string Label, int Width, int Height);

public sealed record ResolutionCompatibility(bool Supported, bool UsesVulkan, string Reason);

public static class GameLoopResolutionCatalog
{
    public static IReadOnlyList<GameLoopResolutionOption> Options { get; } =
    [
        new(0, "SD 720P", "SD 720P", 1280, 720),
        new(1, "HD 1080P", "HD 1080P", 1920, 1080),
        new(2, "Ultra HD 2K", "Ultra HD 2K", 2560, 1440)
    ];

    public static GameLoopResolutionOption FindByResolution(int pubgResolution) =>
        Options.FirstOrDefault(o => o.PubgResolution == pubgResolution) ?? Options[0];

    public static GameLoopResolutionOption FindBySize(int width, int height) =>
        FindByResolution(GameLoopDisplayMapping.PubgResolutionFor(width, height));

    /// <summary>Resolution option for a full profile: explicit Quality gear (4K/2K) wins over the base resolution tile.</summary>
    public static GameLoopResolutionOption FindForProfile(DisplayProfile profile) =>
        FindByResolution(GameLoopDisplayMapping.PubgResolutionForProfile(profile.ClarityGear, profile.Width, profile.Height));

    public static ResolutionCompatibility CheckCompatibility(GameLoopResolutionOption option, RenderApi api, string? gpuName)
    {
        if (option.PubgResolution < 2)
            return new ResolutionCompatibility(true, api == RenderApi.Vulkan, string.Empty);

        var gpu = (gpuName ?? string.Empty).Trim();
        if (IsKnownBelowTwoK(gpu))
        {
            return new ResolutionCompatibility(false, api == RenderApi.Vulkan,
                $"Blocked: GameLoop requires an NVIDIA GTX 1060 or higher for Ultra HD 2K (detected GPU: {gpu}).");
        }

        if (api != RenderApi.Vulkan)
        {
            return new ResolutionCompatibility(true, false,
                "Ultra HD 2K requires Vulkan for reliable operation — set Rendering API to Vulkan in the Engine tab (currently " +
                (api == RenderApi.OpenGLPlus ? "OpenGL+" : "Auto") + ").");
        }

        if (gpu.Length == 0)
        {
            return new ResolutionCompatibility(true, true,
                "GPU not detected; GameLoop lists Ultra HD 2K as requiring an NVIDIA GTX 1060 or higher.");
        }

        return new ResolutionCompatibility(true, true, "Compatible GPU detected. GameLoop lists Ultra HD 2K as requiring an NVIDIA GTX 1060 or higher.");
    }

    /// <summary>
    /// Explains that a 2K/4K target larger than the Windows desktop still gets written explicitly to
    /// GameLoop (Configs.db resolution/landscape size + clarity gear), so the emulator creates a
    /// virtual display of the requested size. Only the visible host window is bounded by the desktop
    /// area — the game still renders at the requested resolution.
    /// </summary>
    public static string? DesktopWindowNote(DisplayProfile profile, double canvasAspect, int monitorWidth, int monitorHeight, bool rtl = false)
    {
        if (monitorWidth <= 0 || monitorHeight <= 0) return null;
        var (targetW, targetH) = GameLoopDisplayMapping.TargetDimensions(profile.ClarityGear, profile.Width, profile.Height, canvasAspect);
        if (targetW <= 0 || targetH <= 0) return null;
        if (targetW <= monitorWidth && targetH <= monitorHeight) return null;

        var quality = GameLoopDisplayMapping.ClarityGearLabel(profile.ClarityGear, profile.Width, profile.Height);
        var pubg = GameLoopDisplayMapping.PubgResolutionForProfile(profile.ClarityGear, profile.Width, profile.Height);
        var pubgLabel = GameLoopDisplayMapping.PubgResolutionMenuLabel(pubg);
        return rtl
            ? $"ملاحظة سطح المكتب: شاشتك {monitorWidth}×{monitorHeight}. ستُكتب الدقة {targetW}×{targetH} صراحةً في Configs.db (الجودة {quality}، دقة اللعب {pubgLabel}) ليُنشئ GameLoop شاشة افتراضية بهذا الحجم ويُكبَّر المحاكي. نافذة GameLoop الظاهرة تبقى محدودة بمساحة سطح المكتب، لكن الشاشة الافتراضية واللعبة تعملان بالدقة المطلوبة."
            : $"Desktop note: your Windows desktop is {monitorWidth}×{monitorHeight}. NITRO TAC writes {targetW}×{targetH} explicitly to Configs.db (Quality {quality}, Gaming Resolution {pubgLabel}) so GameLoop creates a virtual display of that size and the emulator renders larger. The visible GameLoop window stays limited by the desktop area, while the virtual display and game run at the requested size.";
    }

    public static string? ReadPrimaryGpuName()
    {
        try
        {
            using var baseKey = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            if (baseKey == null) return null;
            string? fallback = null;
            foreach (var sub in baseKey.GetSubKeyNames().Where(n => n.All(char.IsDigit)).OrderBy(n => n))
            {
                using var key = baseKey.OpenSubKey(sub);
                var desc = key?.GetValue("DriverDesc") as string;
                if (string.IsNullOrWhiteSpace(desc)) continue;
                if (desc.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) ||
                    desc.Contains("Radeon", StringComparison.OrdinalIgnoreCase) ||
                    desc.Contains("Arc", StringComparison.OrdinalIgnoreCase))
                    return desc.Trim();
                fallback ??= desc.Trim();
            }
            return fallback;
        }
        catch
        {
            return null;
        }
    }

    private static bool IsKnownBelowTwoK(string gpu)
    {
        if (gpu.Length == 0) return false;
        var g = gpu.ToUpperInvariant();
        // Integrated / very old GPUs that cannot satisfy GameLoop's GTX 1060-class requirement.
        if (g.Contains("INTEL") && (g.Contains("HD GRAPHICS") || g.Contains("UHD GRAPHICS") || g.Contains("IRIS"))) return true;
        if (g.Contains("VEGA 8") || g.Contains("VEGA 11")) return true;
        // Old Radeon R5/R7/R9, HD and 500–700 series are below GTX 1060 class; RX 500/6000/7000 etc. are NOT.
        if (Regex.IsMatch(g, @"\bRADEON\s+(?:R[579]|HD|[567]\d\d)\b")) return true;
        if (g.Contains("GTX 10") || g.Contains("GTX 9") || g.Contains("GTX 7") || g.Contains("GTX 6"))
        {
            var digits = new string(g.Where(char.IsDigit).ToArray());
            if (digits.Length >= 3 && int.TryParse(digits[..3], out var model) && model < 1060) return true;
        }
        if (g.Contains(" GT ") && g.Contains("10")) return true;
        return false;
    }
}
