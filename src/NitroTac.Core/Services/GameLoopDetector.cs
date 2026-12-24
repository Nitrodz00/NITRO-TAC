using System.Diagnostics;
using Microsoft.Win32;

namespace NitroTac.Core.Services;

public sealed class GameLoopInstallInfo
{
    public bool Detected { get; init; }
    public string? RootPath { get; init; }
    public string? LauncherExe { get; init; }
    public string? AppMarketExe { get; init; }
    public string? EmulatorExe { get; init; }
    public string? UiCacheFolder { get; init; }
    public bool HasRegistryKey { get; init; }
    public string DetectionSource { get; init; } = "Not found";

    /// <summary>Product version read from the detected GameLoop executables (e.g. "7.0.209.0"), or null when unreadable.</summary>
    public string? Version { get; init; }

    /// <summary>
    /// True for TAC / GLABox build families (GameLoop 7.0.19.x-style headless builds whose backend is
    /// GLABoxHeadless.exe / GLABoxSVC.exe). These keep the emulator layer alive in the background and
    /// can flush stale values into Configs.db-wal after external writes, so the pre-write process gate
    /// must run before any Configs.db write.
    /// </summary>
    public bool IsTacGlaBoxFamily { get; init; }
}

public sealed class GameLoopDetector
{
    public const string RegistrySubKey = @"SOFTWARE\Tencent\MobileGamePC";
    public const string GameLoop7SettingsSubKey = @"SOFTWARE\Tencent\GameLoop\Settings";
    public const string GameLoop7CommonSubKey = @"SOFTWARE\Tencent\GameLoop\Settings\Common";
    public const string GameLoop7AppSubKey = @"SOFTWARE\Tencent\GameLoop\Settings\GameLoop";
    private const string Wow64RegistrySubKey = @"SOFTWARE\WOW6432Node\Tencent\MobileGamePC";

    public static readonly string[] KnownProcessNames =
    [
        "GameLoopEmulator",
        "GameLoop",
        "GameLoopLauncher",
        "GameLoopVm",
        "GameLoopVfs",
        "GameLoopService",
        "GameLoopAssistant",
        "GameLoopAssistantToast",
        "GameLoopDldSvr",
        "GameLoopUpdate",
        "GameLoopInstaller",
        "GameLoopBox",
        "GLABoxSVC",
        "GLABoxHeadless",
        "GLABoxManage",
        "GLABoxSup",
        "GameService_x86_global",
        "AndroidEmulator",
        "AndroidEmulatorEn",
        "AndroidEmulatorEx",
        "aow_exe",
        "AppMarket",
        "AndroidRenderer",
        "CefRendererProcess"
    ];

    /// <summary>
    /// Process names that other software on Windows can share. They are only treated as
    /// GameLoop processes when the executable actually lives under a GameLoop / TxGameAssistant folder.
    /// </summary>
    public static readonly string[] AmbiguousProcessNames =
    [
        "AndroidEmulator",
        "AndroidEmulatorEn",
        "AndroidEmulatorEx",
        "aow_exe",
        "AppMarket",
        "AndroidRenderer",
        "CefRendererProcess"
    ];

    public static bool IsAmbiguousProcessName(string? name) =>
        !string.IsNullOrWhiteSpace(name) &&
        (name.StartsWith("AndroidEmulator", StringComparison.OrdinalIgnoreCase) ||
         AmbiguousProcessNames.Contains(name, StringComparer.OrdinalIgnoreCase));

    /// <summary>Unique GameLoop-owned process names that cannot belong to unrelated software.</summary>
    public static bool IsGameLoopProcessName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;
        return name.StartsWith("GameLoop", StringComparison.OrdinalIgnoreCase) ||
               name.StartsWith("GLABox", StringComparison.OrdinalIgnoreCase) ||
               name.Equals("GameService_x86_global", StringComparison.OrdinalIgnoreCase) ||
               (KnownProcessNames.Contains(name, StringComparer.OrdinalIgnoreCase) && !IsAmbiguousProcessName(name));
    }

    public static bool IsUnderGameLoopPath(string? path) =>
        !string.IsNullOrWhiteSpace(path) &&
        (path.Contains(@"\GameLoop\", StringComparison.OrdinalIgnoreCase) ||
         path.Contains(@"\GameLoopData\", StringComparison.OrdinalIgnoreCase) ||
         path.Contains(@"\Tencent\GameLoop\", StringComparison.OrdinalIgnoreCase) ||
         path.Contains(@"\TxGameAssistant\", StringComparison.OrdinalIgnoreCase));

    /// <summary>True when a process belongs to GameLoop; ambiguous names require a verified GameLoop path.</summary>
    public static bool IsGameLoopProcess(string? processName, string? executablePath)
    {
        if (IsGameLoopProcessName(processName)) return true;
        return IsUnderGameLoopPath(executablePath);
    }

    /// <summary>Fast process classification (never touches disk for unrelated processes).</summary>
    public static bool IsGameLoopProcess(System.Diagnostics.Process proc)
    {
        try
        {
            var name = proc.ProcessName;
            if (IsGameLoopProcessName(name)) return true;
            if (!KnownProcessNames.Contains(name, StringComparer.OrdinalIgnoreCase)) return false;
            string? path = null;
            try { path = proc.MainModule?.FileName; } catch { }
            return IsUnderGameLoopPath(path);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Full classification used before closing GameLoop: also catches renamed helpers that run
    /// from a GameLoop / TxGameAssistant install folder.
    /// </summary>
    public static bool IsGameLoopProcessOrUnderPath(System.Diagnostics.Process proc)
    {
        if (IsGameLoopProcess(proc)) return true;
        try
        {
            string? path = null;
            try { path = proc.MainModule?.FileName; } catch { }
            return IsUnderGameLoopPath(path);
        }
        catch
        {
            return false;
        }
    }

    private static string SanitizeToken(string? raw, string fallback, bool allowDot)
    {
        if (string.IsNullOrWhiteSpace(raw)) return fallback;
        var sb = new System.Text.StringBuilder(raw.Length);
        foreach (var ch in raw.Trim())
        {
            if (char.IsLetterOrDigit(ch) || ch == '_' || (allowDot && ch == '.'))
                sb.Append(ch);
        }
        var cleaned = sb.ToString();
        if (cleaned.Length == 0 || cleaned.Contains("..", StringComparison.Ordinal)) return fallback;
        return cleaned.Length > 128 ? cleaned[..128] : cleaned;
    }

    /// <summary>Arguments that make GameLoopLauncher.exe boot a game directly, skipping the market UI.</summary>
    public static string BuildDirectLaunchArgs(string packageName, string emulatorExeName = "GameLoopEmulator.exe")
    {
        var pkg = SanitizeToken(packageName, "com.tencent.ig", allowDot: true);
        var rawProc = string.IsNullOrWhiteSpace(emulatorExeName) ? string.Empty : Path.GetFileName(emulatorExeName);
        var proc = SanitizeToken(rawProc, "GameLoopEmulator.exe", allowDot: true);
        if (!proc.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) proc += ".exe";
        return $"--from \"2\" --launch-pkg-name \"{pkg}\" --launch-proc-name \"{proc}\"";
    }

    public static string DirectLaunchArgsFor(GameLaunchTarget target, GameLoopInstallInfo install)
    {
        var emuName = !string.IsNullOrWhiteSpace(install.EmulatorExe)
            ? Path.GetFileName(install.EmulatorExe)
            : "GameLoopEmulator.exe";
        return BuildDirectLaunchArgs(target.PackageName, emuName);
    }

    /// <summary>Installed game icon (e.g. PUBG Mobile) if GameLoop extracted one, otherwise null.</summary>
    public static string? GetGameIconPath(string packageName)
    {
        if (string.IsNullOrWhiteSpace(packageName) ||
            packageName.Contains("..", StringComparison.Ordinal) ||
            packageName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            packageName.Contains('/') || packageName.Contains('\\'))
            return null;
        var appsRoot = Path.GetFullPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Tencent", "GameLoop", "apps"));
        var path = Path.GetFullPath(Path.Combine(appsRoot, packageName, $"{packageName}.ico"));
        if (!path.StartsWith(appsRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            return null;
        return File.Exists(path) ? path : null;
    }

    /// <summary>True only if the folder really contains GameLoop executables (or versioned subfolders that do).</summary>
    public static bool IsUsableOverride(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) return false;
        string[] directFiles =
        [
            "GameLoopLauncher.exe", "GameLoopEmulator.exe", "GameLoop.exe", "AppMarket.exe",
            Path.Combine("AppMarket", "AppMarket.exe")
        ];
        if (directFiles.Any(f => File.Exists(Path.Combine(path, f)))) return true;
        try
        {
            return Directory.EnumerateDirectories(path).Any(d =>
                File.Exists(Path.Combine(d, "GameLoopEmulator.exe")) ||
                File.Exists(Path.Combine(d, "GameLoop.exe")) ||
                File.Exists(Path.Combine(d, "GameLoopLauncher.exe")) ||
                File.Exists(Path.Combine(d, "AppMarket.exe")));
        }
        catch
        {
            return false;
        }
    }

    public GameLoopInstallInfo Detect(string? manualOverridePath = null)
    {
        // A stale override (e.g. an old, emptied version folder left after a GameLoop update)
        // must never shadow the real installation.
        if (IsUsableOverride(manualOverridePath))
        {
            var overrideInfo = BuildInfo(manualOverridePath!, "Manual override");
            if (overrideInfo.Detected) return overrideInfo;
        }

        // 1. Check standard registry locations (read-only).
        var fromReg = TryReadInstallPath(RegistryHive.LocalMachine, Wow64RegistrySubKey)
                   ?? TryReadInstallPath(RegistryHive.LocalMachine, RegistrySubKey)
                   ?? TryReadInstallPath(RegistryHive.CurrentUser, RegistrySubKey);

        if (!string.IsNullOrWhiteSpace(fromReg) && Directory.Exists(fromReg))
            return BuildInfo(fromReg, "Windows Registry");

        // 2. Check common install directories across fixed drives.
        foreach (var drive in DriveInfo.GetDrives().Where(d =>
                 {
                     try { return d.DriveType == DriveType.Fixed && d.IsReady; }
                     catch { return false; }
                 }))
        {
            string[] candidates =
            [
                Path.Combine(drive.RootDirectory.FullName, "Program Files", "GameLoop", "Application"),
                Path.Combine(drive.RootDirectory.FullName, "Program Files", "GameLoop"),
                Path.Combine(drive.RootDirectory.FullName, "Program Files", "TxGameAssistant"),
                Path.Combine(drive.RootDirectory.FullName, "Program Files (x86)", "TxGameAssistant"),
                Path.Combine(drive.RootDirectory.FullName, "TxGameAssistant"),
                Path.Combine(drive.RootDirectory.FullName, "GameLoop")
            ];

            foreach (var candidate in candidates)
            {
                if (!Directory.Exists(candidate)) continue;
                var info = BuildInfo(candidate, $"Disk scan ({drive.Name})");
                if (info.Detected) return info;
            }
        }

        return new GameLoopInstallInfo
        {
            Detected = false,
            HasRegistryKey = HasUserRegistryKey(),
            DetectionSource = "Not detected (safe preview mode active)"
        };
    }

    public static bool HasUserRegistryKey()
    {
        try
        {
            using var k1 = Registry.CurrentUser.OpenSubKey(RegistrySubKey);
            using var k2 = Registry.CurrentUser.OpenSubKey(GameLoop7SettingsSubKey);
            return k1 != null || k2 != null;
        }
        catch
        {
            return false;
        }
    }

    private static string? TryReadInstallPath(RegistryHive hive, string subKey)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Default);
            using var key = baseKey.OpenSubKey(subKey);
            var raw = key?.GetValue("InstallPath") as string
                   ?? key?.GetValue("Path") as string;
            if (string.IsNullOrWhiteSpace(raw))
                return null;
            return Path.GetFullPath(raw.Trim().Trim('"'));
        }
        catch
        {
            return null;
        }
    }

    private static GameLoopInstallInfo BuildInfo(string root, string source)
    {
        string? FindFile(string baseDir, string relative)
        {
            var full = Path.Combine(baseDir, relative);
            return File.Exists(full) ? full : null;
        }

        // Accept the top-level install folder ("...\GameLoop") as well as "...\GameLoop\Application".
        var appSub = Path.Combine(root, "Application");
        if (Directory.Exists(appSub) && !File.Exists(Path.Combine(root, "GameLoopEmulator.exe")))
            root = appSub;

        var parentDir = Directory.GetParent(root)?.FullName;
        var launcher = FindFile(root, "GameLoopLauncher.exe")
                    ?? (parentDir != null ? FindFile(parentDir, "GameLoopLauncher.exe") : null);

        var appMarket = FindFile(root, @"AppMarket\AppMarket.exe")
                     ?? FindFile(root, "AppMarket.exe")
                     ?? FindFile(root, "GameLoop.exe");
        var emulator = FindFile(root, "GameLoopEmulator.exe")
                    ?? FindFile(root, @"UI\AndroidEmulatorEn.exe")
                    ?? FindFile(root, @"UI\AndroidEmulatorEx.exe")
                    ?? FindFile(root, @"UI\AndroidEmulator.exe")
                    ?? FindFile(root, "GameLoop.exe");

        // Handle versioned folders like Program Files\GameLoop\Application\7.0.209.0
        if (appMarket == null && emulator == null && Directory.Exists(root))
        {
            static Version? ParseVersion(string dir)
            {
                var name = Path.GetFileName(dir);
                return Version.TryParse(name.Split('-')[0], out var v) ? v : null;
            }
            string? versionDir = null;
            try
            {
                versionDir = Directory.EnumerateDirectories(root)
                    .Select(d => (Dir: d, Ver: ParseVersion(d)))
                    .Where(x => x.Ver != null && (
                        File.Exists(Path.Combine(x.Dir, "GameLoopEmulator.exe")) ||
                        File.Exists(Path.Combine(x.Dir, "GameLoop.exe")) ||
                        File.Exists(Path.Combine(x.Dir, "AppMarket.exe"))))
                    .OrderByDescending(x => x.Ver)
                    .Select(x => x.Dir)
                    .FirstOrDefault();
            }
            catch
            {
                versionDir = null;
            }
            if (versionDir != null)
            {
                root = versionDir;
                parentDir = Directory.GetParent(root)?.FullName;
                launcher = FindFile(root, "GameLoopLauncher.exe")
                        ?? launcher
                        ?? (parentDir != null ? FindFile(parentDir, "GameLoopLauncher.exe") : null);
                appMarket = FindFile(root, "GameLoop.exe") ?? FindFile(root, "AppMarket.exe");
                emulator = FindFile(root, "GameLoopEmulator.exe") ?? appMarket;
            }
        }

        var detected = launcher != null || appMarket != null || emulator != null;
        var version = TryReadExeVersion(emulator) ?? TryReadExeVersion(appMarket) ?? TryReadExeVersion(launcher);
        var isTac = File.Exists(Path.Combine(root, "GLABoxHeadless.exe")) ||
                    File.Exists(Path.Combine(root, "GLABoxSVC.exe")) ||
                    (parentDir != null && (File.Exists(Path.Combine(parentDir, "GLABoxHeadless.exe")) ||
                                           File.Exists(Path.Combine(parentDir, "GLABoxSVC.exe"))));
        var cacheDir = Path.Combine(root, "UI", "ShaderCache");
        if (!Directory.Exists(cacheDir)) cacheDir = Path.Combine(root, "logs");
        if (!Directory.Exists(cacheDir)) cacheDir = Path.Combine(root, "UI", "Temp");

        return new GameLoopInstallInfo
        {
            Detected = detected,
            RootPath = detected ? root : null,
            LauncherExe = launcher,
            AppMarketExe = appMarket,
            EmulatorExe = emulator,
            UiCacheFolder = detected && Directory.Exists(cacheDir) ? cacheDir : null,
            HasRegistryKey = HasUserRegistryKey(),
            DetectionSource = detected ? source : "Not detected (safe preview mode active)",
            Version = detected ? version : null,
            IsTacGlaBoxFamily = detected && isTac
        };
    }

    /// <summary>Reads the product/file version stamped into a GameLoop executable (null when unreadable or unversioned).</summary>
    private static string? TryReadExeVersion(string? exePath)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath)) return null;
            var info = FileVersionInfo.GetVersionInfo(exePath);
            var version = string.IsNullOrWhiteSpace(info.ProductVersion)
                ? info.FileVersion
                : info.ProductVersion;
            if (string.IsNullOrWhiteSpace(version)) return null;
            var cleaned = version.Trim();
            return cleaned == "0.0.0.0" || cleaned == "0.0" ? null : cleaned;
        }
        catch
        {
            return null;
        }
    }
}
