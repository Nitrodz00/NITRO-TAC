namespace NitroTac.Core.Models;

public sealed class AppSettings
{
    public string Language { get; set; } = "en"; // "en" or "ar"
    public bool AutoBackupBeforeApply { get; set; } = true;
    public string? GameLoopInstallPathOverride { get; set; }
    public bool ObsFriendlyMode { get; set; }
    public bool DiscordFriendlyMode { get; set; }
    public bool ChromeFriendlyMode { get; set; }
    public bool MinimizeToTrayOnClose { get; set; } = true;
    public bool BlockGameLoopAutoStart { get; set; }
    public bool StartGuardAtSignIn { get; set; }
    public bool DesktopShortcutsEnabled { get; set; }
    public int MouseSpeed { get; set; } = 10; // 1..20 Windows pointer speed
    public string EnginePriority { get; set; } = "Above Normal"; // Normal | Above Normal | High
    public string LogicalCpusSpec { get; set; } = string.Empty; // e.g. "0-3, 6"
    public bool PreventPowerThrottling { get; set; } = true;
    public string PowerPlanMode { get; set; } = "high"; // "high" | "ultimate"
    public bool DisableMouseAccelerationInSession { get; set; } = true;
    public bool IncludeKeymapOnApply { get; set; } = true;
    public bool ApplyPubgInGameOnApply { get; set; } = true;
    public bool ApplySessionSettingsOnOptimize { get; set; } = true;
    public string LastProfileName { get; set; } = "Balanced 1080p · 90 FPS";
    public bool RestoreSessionOnStartupPrompt { get; set; } = true;
    public bool QuickStartGuideCompleted { get; set; }
    public bool MusicPlaybackEnabled { get; set; } = true;
    public double MusicVolume { get; set; } = MusicSettings.DefaultVolume;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
