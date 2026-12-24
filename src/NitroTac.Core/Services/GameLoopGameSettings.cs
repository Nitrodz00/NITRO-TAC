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

    public static GameLoopResolutionOption FindBySize(int width, int height)
    {
        foreach (var option in Options)
            if (option.Width == width && option.Height == height) return option;
        // Older profiles may still hold 4K: the tool offers PUBG's real options, so map high tiers to 2K.
        if (width >= 2560 || height >= 1440) return Options[2];
        return Options[0];
    }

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
    /// GameLoop caps the render clarity gear to the Windows monitor's maximum (its log reports
    /// "max clarity: 1080p" on a 1920×1080 desktop). A larger requested render size is still written,
    /// but GameLoop will clamp or refuse to show it, so the user must be warned honestly.
    /// </summary>
    public static string? MonitorCapWarning(int renderWidth, int renderHeight, int monitorWidth, int monitorHeight)
    {
        if (monitorWidth <= 0 || monitorHeight <= 0 || renderWidth <= 0 || renderHeight <= 0) return null;
        if (renderWidth <= monitorWidth && renderHeight <= monitorHeight) return null;
        return $"Display cap: your Windows desktop is {monitorWidth}×{monitorHeight}, but the requested render size/clarity is {renderWidth}×{renderHeight}. " +
               $"GameLoop clamps clarity to the monitor maximum (its log reports max clarity 1080p on a 1080p desktop), so {renderWidth}×{renderHeight} can be written to Configs.db but will stay unavailable or downscaled in GameLoop until the monitor/desktop mode supports it.";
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
