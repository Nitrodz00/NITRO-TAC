using NitroTac.Core.Models;

namespace NitroTac.Core.Services;

/// <summary>
/// Pure planning helpers shared by the live preview, the final summary dialog and the tests.
/// No I/O here: it describes what the unified Apply will change without touching GameLoop.
/// </summary>
public static class UnifiedOptimizationPlanner
{
    public static PubgInGameApplyRequest? BuildPubgRequest(DisplayProfile profile)
    {
        if (DisplayProfile.IsInGameQualityComingSoon(profile.InGameGraphicsTarget) ||
            DisplayProfile.IsInGameQualityComingSoon(profile.InGameLobbyGraphicsTarget) ||
            DisplayProfile.IsInGameQualityComingSoon(profile.EffectiveLobbyGraphicsTarget))
            return null;
        var quality = PubgGraphicsTierCatalog.FindQuality(profile.InGameGraphicsTarget);
        var frame = PubgGraphicsTierCatalog.FindFrame(profile.InGameFrameRateTarget);
        // Active.sav is patched for all four fields together; both Match targets must be concrete.
        if (quality == null || frame == null) return null;
        var lobbyQuality = PubgGraphicsTierCatalog.FindQuality(profile.EffectiveLobbyGraphicsTarget) ?? quality;
        var lobbyFrame = PubgGraphicsTierCatalog.FindFrame(profile.EffectiveLobbyFrameRateTarget) ?? frame;
        if (!PubgGraphicsTierCatalog.IsInRange(quality.Value, frame.Value) ||
            !PubgGraphicsTierCatalog.IsInRange(lobbyQuality.Value, lobbyFrame.Value))
            return null;
        return new PubgInGameApplyRequest(quality.Value, frame.Value, true, LaunchAfter: false, WaitForGameAfterLaunch: false)
        {
            LobbyQuality = lobbyQuality.Value,
            LobbyFrameRate = lobbyFrame.Value
        };
    }

    public static string? DescribePubgRequest(DisplayProfile profile)
    {
        var req = BuildPubgRequest(profile);
        if (req == null) return null;
        var lq = req.LobbyQuality ?? req.Quality;
        var lf = req.LobbyFrameRate ?? req.FrameRate;
        return $"Match {PubgGraphicsTierCatalog.MenuQualityLabel(req.Quality)} + {PubgGraphicsTierCatalog.MenuFrameLabel(req.FrameRate)}, " +
               $"Lobby {PubgGraphicsTierCatalog.MenuQualityLabel(lq)} + {PubgGraphicsTierCatalog.MenuFrameLabel(lf)}";
    }

    public static string DescribeWindow(WindowSelection? selection, DeviceProfile? device)
    {
        if (selection == null) return string.Empty;
        var res = WindowSelectionService.Resolve(selection, device);
        var prefix = res.IsAuto ? "Auto → " : string.Empty;
        return $"{prefix}{res.Profile.Name} ({res.Profile.Dimensions} · {res.Profile.AspectLabel})";
    }

    public static IReadOnlyList<ConfigDiffLine> BuildLiveDiff(
        DisplayProfile savedDisplay,
        DisplayProfile pendingDisplay,
        WindowSelection savedWindow,
        WindowSelection pendingWindow,
        DeviceProfile? device,
        DeviceProfile? savedDevice = null)
    {
        var diffs = new List<ConfigDiffLine>(DisplayConfigService.DiffProfiles(savedDisplay, pendingDisplay));
        var oldWindow = DescribeWindow(savedWindow, device);
        var newWindow = DescribeWindow(pendingWindow, device);
        if (!string.Equals(oldWindow, newWindow, StringComparison.Ordinal))
            diffs.Add(new ConfigDiffLine("Window", oldWindow, newWindow));
        if (device != null && savedDevice != null)
        {
            var oldIdentity = $"{savedDevice.Name} ({savedDevice.Manufacturer} {savedDevice.Model} / {savedDevice.Board})";
            var newIdentity = $"{device.Name} ({device.Manufacturer} {device.Model} / {device.Board})";
            if (!string.Equals(oldIdentity, newIdentity, StringComparison.Ordinal))
                diffs.Add(new ConfigDiffLine("Device profile", oldIdentity, newIdentity));
            if (device.CpuCores != savedDevice.CpuCores)
                diffs.Add(new ConfigDiffLine("Emulator CPU cores", savedDevice.CpuCores.ToString(), device.CpuCores.ToString()));
            if (device.RamMb != savedDevice.RamMb)
                diffs.Add(new ConfigDiffLine("Emulator RAM (MB)", savedDevice.RamMb.ToString(), device.RamMb.ToString()));
        }
        return diffs;
    }

    public static IReadOnlyList<string> BuildWarnings(
        DisplayProfile pendingDisplay,
        WindowSelection pendingWindow,
        DeviceProfile? device,
        RenderApi pendingApi,
        string? gpuName,
        bool applyPubgInGame,
        bool keymapAutoApply,
        int monitorWidth = 0,
        int monitorHeight = 0)
    {
        var warnings = new List<string>();
        var window = WindowSelectionService.Resolve(pendingWindow, device);
        if (!window.AspectSupported) warnings.Add(window.Warning);

        var resOption = GameLoopResolutionCatalog.FindForProfile(pendingDisplay);
        var compat = GameLoopResolutionCatalog.CheckCompatibility(resOption, pendingApi, gpuName);
        if (!compat.Supported) warnings.Add(compat.Reason);
        else if (resOption.PubgResolution >= 2 && !string.IsNullOrWhiteSpace(compat.Reason)) warnings.Add(compat.Reason);

        var derivedGear = GameLoopDisplayMapping.ClarityForResolution(pendingDisplay.Width, pendingDisplay.Height);
        if (DisplayProfile.IsClarityGearComingSoon(pendingDisplay.ClarityGear))
            warnings.Add("Quad HD 2K and Ultra HD 4K clarity gear options are locked (Coming Soon) and will not be applied.");
        else if (pendingDisplay.ClarityGear is >= 1 and <= 5 && pendingDisplay.ClarityGear != derivedGear)
        {
            var (targetW, targetH) = GameLoopDisplayMapping.TargetDimensions(pendingDisplay.ClarityGear, pendingDisplay.Width, pendingDisplay.Height, window.Profile.Aspect);
            var pubgLabel = GameLoopDisplayMapping.PubgResolutionMenuLabel(
                GameLoopDisplayMapping.PubgResolutionForProfile(pendingDisplay.ClarityGear, pendingDisplay.Width, pendingDisplay.Height));
            warnings.Add($"GameLoop Quality clarity gear is set manually to {GameLoopDisplayMapping.ClarityGearLabel(pendingDisplay.ClarityGear, pendingDisplay.Width, pendingDisplay.Height)} " +
                         $"(override; base resolution is {pendingDisplay.Width}×{pendingDisplay.Height}); the emulator virtual display will be written as {targetW}×{targetH} for this Window aspect with Gaming Resolution {pubgLabel}.");
        }
        var desktopNote = GameLoopResolutionCatalog.DesktopWindowNote(pendingDisplay, window.Profile.Aspect, monitorWidth, monitorHeight);
        if (desktopNote != null) warnings.Add(desktopNote);

        if (!keymapAutoApply)
            warnings.Add("Window keymap auto-apply is OFF in Mouse & Keys: the selected Window layout and its supported aspect will not be written by Apply optimization.");

        if (applyPubgInGame)
        {
            var lockedInGameQuality = DisplayProfile.IsInGameQualityComingSoon(pendingDisplay.InGameGraphicsTarget) ||
                                      DisplayProfile.IsInGameQualityComingSoon(pendingDisplay.InGameLobbyGraphicsTarget);
            var req = BuildPubgRequest(pendingDisplay);
            if (lockedInGameQuality)
                warnings.Add("Extreme HDR is locked (Coming Soon) in Match and Lobby quality and will not be patched to Active.sav.");
            else if (req != null)
                warnings.Add("PUBG GRAPHICS (experimental): Active.sav will be backed up, patched, byte-exact read-back verified, and re-read after relaunch over GameLoop's ADB bridge. Confirm the result visually in PUBG > Settings > Graphics.");
            else if (!string.Equals(pendingDisplay.InGameGraphicsTarget, "Auto", StringComparison.OrdinalIgnoreCase) ||
                     !string.Equals(pendingDisplay.InGameFrameRateTarget, "Auto", StringComparison.OrdinalIgnoreCase))
                warnings.Add("PUBG GRAPHICS patch skipped: choose both Match quality and Match frame rate (non-Auto) to patch Active.sav over ADB.");
        }

        return warnings;
    }
}
