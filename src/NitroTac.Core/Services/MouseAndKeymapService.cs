using System.Runtime.InteropServices;
using NitroTac.Core.Models;

namespace NitroTac.Core.Services;

public sealed class MouseAndKeymapService
{
    private const uint SPI_GETMOUSE = 0x0003;
    private const uint SPI_SETMOUSE = 0x0004;
    private const uint SPI_GETMOUSESPEED = 0x0070;
    private const uint SPI_SETMOUSESPEED = 0x0071;
    private const uint SPIF_UPDATEINIFILE = 0x01;
    private const uint SPIF_SENDCHANGE = 0x02;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SystemParametersInfo(uint uiAction, uint uiParam, int[] pvParam, uint fWinIni);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SystemParametersInfo(uint uiAction, uint uiParam, ref int pvParam, uint fWinIni);

    private readonly JsonStore _store;
    private readonly string? _baseKeymapFile;

    public MouseAndKeymapService(JsonStore store, string? baseKeymapFile = null)
    {
        _store = store;
        _baseKeymapFile = baseKeymapFile;
    }

    public static (int[] Params, int Speed, bool EnhancePointerPrecision) ReadWindowsMouseState()
    {
        var mouseParams = new int[3];
        var speed = 10;
        try
        {
            SystemParametersInfo(SPI_GETMOUSE, 0, mouseParams, 0);
            SystemParametersInfo(SPI_GETMOUSESPEED, 0, ref speed, 0);
        }
        catch { }
        return (mouseParams, speed, mouseParams[2] != 0);
    }

    public static bool SetEnhancePointerPrecision(bool enabled)
    {
        try
        {
            var current = new int[3];
            if (!SystemParametersInfo(SPI_GETMOUSE, 0, current, 0))
                return false;

            if (enabled)
            {
                current[0] = 6;
                current[1] = 10;
                current[2] = 1;
            }
            else
            {
                current[0] = 0;
                current[1] = 0;
                current[2] = 0;
            }

            return SystemParametersInfo(SPI_SETMOUSE, 0, current, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);
        }
        catch
        {
            return false;
        }
    }

    public static bool SetMouseSpeed(int speed)
    {
        try
        {
            var s = Math.Clamp(speed, 1, 20);
            return SystemParametersInfo(SPI_SETMOUSESPEED, 0, ref s, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);
        }
        catch
        {
            return false;
        }
    }

    public static bool RestoreMouseState(int[]? originalParams, int? originalSpeed)
    {
        try
        {
            var (currentParams, currentSpeed, _) = ReadWindowsMouseState();
            var targetSpeed = originalSpeed.HasValue ? Math.Clamp(originalSpeed.Value, 1, 20) : (int?)null;

            if (originalParams is { Length: 3 } && !currentParams.SequenceEqual(originalParams))
                SystemParametersInfo(SPI_SETMOUSE, 0, originalParams, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);

            if (targetSpeed.HasValue && currentSpeed != targetSpeed.Value)
            {
                var s = targetSpeed.Value;
                SystemParametersInfo(SPI_SETMOUSESPEED, 0, ref s, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);
            }

            // SPI_SETMOUSESPEED returns FALSE on some systems even when the value is already active,
            // so verify the real state via read-back instead of trusting the API return value.
            var (afterParams, afterSpeed, _) = ReadWindowsMouseState();
            var paramsOk = originalParams is not { Length: 3 } || afterParams.SequenceEqual(originalParams);
            var speedOk = !targetSpeed.HasValue || afterSpeed == targetSpeed.Value;
            return paramsOk && speedOk;
        }
        catch
        {
            return false;
        }
    }

    public const string ActiveKeymapFile = "keymap_active.json";
    private const string OriginalActiveBackupFile = "keymap_active_original.json";

    public KeymapLayout LoadActiveKeymap() =>
        SanitizeLayout(_store.Load(ActiveKeymapFile, () => PresetCatalog.CreateKeymapPreset(1920, 1080, "1080p Standard HUD")));

    public void SaveActiveKeymap(KeymapLayout layout)
    {
        SanitizeLayout(layout);
        layout.UpdatedAt = DateTimeOffset.UtcNow;
        _store.Save(ActiveKeymapFile, layout);
    }

    /// <summary>
    /// Normalizes layouts loaded from disk/import: malformed JSON can contain null lists or pins,
    /// out-of-range coordinates and oversized labels. Never throws for salvageable content.
    /// </summary>
    public static KeymapLayout SanitizeLayout(KeymapLayout layout)
    {
        layout.Bindings ??= [];
        layout.Bindings.RemoveAll(b => b is null);
        const int maxBindings = 250;
        if (layout.Bindings.Count > maxBindings)
            layout.Bindings.RemoveRange(maxBindings, layout.Bindings.Count - maxBindings);
        layout.Id = Truncate(layout.Id, 64, "keymap");
        layout.Name = Truncate(layout.Name, 120, "Keymap");
        layout.Perspective = Truncate(layout.Perspective, 32, "tps");
        layout.ProfileId = Truncate(layout.ProfileId, 64, "1920x1080");
        if (layout.ReferenceImagePath is { Length: > 260 })
            layout.ReferenceImagePath = null;
        foreach (var pin in layout.Bindings)
        {
            pin.Id = Truncate(pin.Id, 32, "pin");
            pin.KeyLabel = Truncate(pin.KeyLabel, 24, "?");
            pin.ActionName = Truncate(pin.ActionName, 64, "Action");
            if (double.IsNaN(pin.XPercent) || double.IsInfinity(pin.XPercent)) pin.XPercent = 50;
            if (double.IsNaN(pin.YPercent) || double.IsInfinity(pin.YPercent)) pin.YPercent = 50;
            if (double.IsNaN(pin.SizePercent) || double.IsInfinity(pin.SizePercent)) pin.SizePercent = 100;
        }
        KeymapLayoutEngine.ClampPins(layout);
        return layout;
    }

    private static string Truncate(string? raw, int maxLength, string fallback)
    {
        if (string.IsNullOrWhiteSpace(raw)) return fallback;
        var trimmed = raw.Trim();
        return trimmed.Length > maxLength ? trimmed[..maxLength] : trimmed;
    }

    private static string ProfileFileKey(PerspectiveAspectProfile profile) =>
        $"keymap_profile_{PerspectiveProfileCatalog.StorageKey(profile)}.json";

    /// <summary>
    /// Loads the layout belonging to one perspective profile. Every profile has its own file,
    /// seeded with the ready GL FINAL map adapted to that canvas, so editing or applying one
    /// profile never touches another profile's saved layout.
    /// </summary>
    public KeymapLayout LoadProfileKeymap(PerspectiveAspectProfile profile)
    {
        var layout = SanitizeLayout(_store.Load(ProfileFileKey(profile), () => PerspectiveKeymapCatalog.CreateReady(profile, _baseKeymapFile)));
        layout.ProfileId = PerspectiveProfileCatalog.StorageKey(profile);
        layout.ResolutionWidth = profile.Width;
        layout.ResolutionHeight = profile.Height;

        if (layout.MappingVersion != GameLoopKeymapTransform.MappingVersion &&
            TryRebaseLegacyProfileKeymap(profile, layout))
        {
            _store.Save(ProfileFileKey(profile), layout);
        }
        return layout;
    }

    /// <summary>
    /// Saved profiles written before the calibrated mapping (MappingVersion 0/1) hold coordinates
    /// from the old horizontal squeeze. Rebase them onto the current mapping while keeping the
    /// user's own pin edits (delta vs the legacy default), so an untouched old layout becomes
    /// exactly the new default and a customised one keeps its relative tweaks.
    /// </summary>
    private bool TryRebaseLegacyProfileKeymap(PerspectiveAspectProfile profile, KeymapLayout layout)
    {
        GameLoopKeymapImportService.ParsedKeymap template;
        try
        {
            template = GameLoopKeymapTransform.LoadTemplate(_baseKeymapFile);
        }
        catch
        {
            return false;
        }
        if (string.IsNullOrEmpty(template.SolutionXml)) return false;

        var legacy = PerspectiveKeymapCatalog.CreateReadyLegacy(profile, template);
        var fresh = PerspectiveKeymapCatalog.CreateReady(profile, template);
        var legacyById = new Dictionary<string, KeyBindingPin>(StringComparer.Ordinal);
        foreach (var pin in legacy.Bindings) legacyById[pin.Id] = pin;
        var freshById = new Dictionary<string, KeyBindingPin>(StringComparer.Ordinal);
        foreach (var pin in fresh.Bindings) freshById[pin.Id] = pin;

        var sameOrder = layout.Bindings.Count == legacy.Bindings.Count && layout.Bindings.Count == fresh.Bindings.Count;
        for (var i = 0; i < layout.Bindings.Count; i++)
        {
            var pin = layout.Bindings[i];
            if (!legacyById.TryGetValue(pin.Id, out var oldDefault) || !freshById.TryGetValue(pin.Id, out var newDefault))
            {
                if (!sameOrder) continue;
                oldDefault = legacy.Bindings[i];
                newDefault = fresh.Bindings[i];
            }
            pin.XPercent = Math.Round(newDefault.XPercent + (pin.XPercent - oldDefault.XPercent), 2);
            pin.YPercent = Math.Round(newDefault.YPercent + (pin.YPercent - oldDefault.YPercent), 2);
        }
        layout.MappingVersion = GameLoopKeymapTransform.MappingVersion;
        SanitizeLayout(layout);
        return true;
    }

    public void SaveProfileKeymap(PerspectiveAspectProfile profile, KeymapLayout layout)
    {
        var key = PerspectiveProfileCatalog.StorageKey(profile);
        SanitizeLayout(layout);
        layout.ProfileId = key;
        layout.Id = $"ready-{key}";
        layout.Name = $"GL FINAL · {profile.Width}×{profile.Height}";
        layout.Perspective = "ready";
        layout.ResolutionWidth = profile.Width;
        layout.ResolutionHeight = profile.Height;
        layout.UpdatedAt = DateTimeOffset.UtcNow;
        _store.Save(ProfileFileKey(profile), layout);
    }

    /// <summary>Restores the ready GL FINAL layout for one profile (discards user edits for that profile only).</summary>
    public KeymapLayout RevertProfileKeymap(PerspectiveAspectProfile profile)
    {
        var fresh = PerspectiveKeymapCatalog.CreateReady(profile, _baseKeymapFile);
        SaveProfileKeymap(profile, fresh);
        return fresh;
    }

    /// <summary>
    /// Applies a profile layout as the active layout. The player's original active layout is
    /// backed up once (never overwritten on later applies) so it can always be restored.
    /// Only keymap_active.json is written; per-profile files stay untouched.
    /// </summary>
    public void ApplyProfileKeymap(KeymapLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        SanitizeLayout(layout);
        var path = _store.GetPath(ActiveKeymapFile);
        var backup = _store.GetPath(OriginalActiveBackupFile);
        if (!File.Exists(backup))
        {
            if (File.Exists(path))
            {
                var tmp = backup + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    File.Copy(path, tmp, overwrite: true);
                    File.Move(tmp, backup, overwrite: true);
                }
                catch
                {
                    try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                    throw;
                }
            }
            else
            {
                var original = _store.Load(ActiveKeymapFile, () => PresetCatalog.CreateKeymapPreset(1920, 1080, "1080p Standard HUD"));
                _store.Save(OriginalActiveBackupFile, SanitizeLayout(original));
            }
        }
        layout.UpdatedAt = DateTimeOffset.UtcNow;
        _store.Save(ActiveKeymapFile, layout);
    }

    public bool HasOriginalActiveBackup() => File.Exists(_store.GetPath(OriginalActiveBackupFile));

    /// <summary>Restores the active layout that existed before the first profile apply.</summary>
    public bool RestoreOriginalActiveKeymap()
    {
        var backup = _store.GetPath(OriginalActiveBackupFile);
        if (!File.Exists(backup)) return false;
        KeymapLayout? original;
        try
        {
            original = _store.Deserialize<KeymapLayout>(File.ReadAllText(backup));
        }
        catch
        {
            return false;
        }
        if (original == null) return false;
        SanitizeLayout(original);
        _store.Save(ActiveKeymapFile, original);
        return true;
    }

    public void ExportKeymap(KeymapLayout layout, string filePath)
    {
        ArgumentNullException.ThrowIfNull(layout);
        SanitizeLayout(layout);
        layout.UpdatedAt = DateTimeOffset.UtcNow;
        File.WriteAllText(filePath, _store.Serialize(layout));
    }

    public KeymapLayout? ImportKeymap(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            return null;
        try
        {
            var json = File.ReadAllText(filePath);
            var layout = _store.Deserialize<KeymapLayout>(json);
            return layout == null ? null : SanitizeLayout(layout);
        }
        catch
        {
            return null;
        }
    }
}
