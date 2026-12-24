using System.Buffers.Binary;
using System.Text;

namespace NitroTac.Core.Services;

public sealed record PubgQualityOption(int Value, string Label, string Note);

public sealed record PubgFrameOption(int Value, string Label, string Aliases, string Note);

/// <summary>
/// Real PUBG Mobile 4.7 in-game graphics ladder. Labels follow the option names shown in PUBG's
/// Graphics → Customize menus (Combat quality: Lowest / Smooth / Balanced / HD / HDR / Ultra HD /
/// Extreme HDR; frame rate: Low / Medium / High / Ultra / Extreme / Extreme+ / 120 FPS).
/// Save values verified live: 8 (120 FPS / Ultra Extreme) and 6 (Ultra HD / Ultra HDR) with ~112 FPS
/// observed; 5 (HDR), 2 (Smooth) were also read from the live save. Tiers that appear in the menu
/// but were not individually relaunch-verified keep their save value mapped by the ladder order and
/// are range-validated only — they are never presented as separately verified.
/// </summary>
public static class PubgGraphicsTierCatalog
{
    public static IReadOnlyList<PubgQualityOption> Qualities { get; } =
    [
        new(1, "Lowest", "Lowest load · menu label Lowest (formerly Super Smooth)"),
        new(2, "Smooth", "Verified live save value 2 · default for many devices"),
        new(3, "Balanced", "Middle tier"),
        new(4, "HD", "High detail"),
        new(5, "HDR", "Verified live save value 5 · high dynamic range tier"),
        new(6, "Ultra HD", "Verified live save value 6 · Ultra HD (save/file catalog alias: Ultra HDR)"),
        new(7, "Extreme HDR", "Highest menu tier · needs Vulkan + flagship device profile")
    ];

    public static IReadOnlyList<PubgFrameOption> FrameRates { get; } =
    [
        new(2, "Low", "Power Saving", "Lowest frame cap"),
        new(3, "Medium", "Medium", "Medium frame cap"),
        new(4, "High", "60 FPS", "High tier · emulator FPS cap 60 recommended"),
        new(5, "Ultra", "Ultra", "Above High"),
        new(6, "Extreme", "90 FPS", "Extreme tier · emulator FPS cap 90 recommended"),
        new(7, "Extreme+", "Extreme+", "Above Extreme"),
        new(8, "120 FPS", "Ultra Extreme", "Verified live save value 8 · ~112 FPS observed on 120 FPS emulator cap")
    ];

    private static bool Matches(string candidate, string? label, string aliases)
    {
        if (string.Equals(label, candidate, StringComparison.OrdinalIgnoreCase)) return true;
        if (string.IsNullOrWhiteSpace(aliases)) return false;
        foreach (var alias in aliases.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (string.Equals(candidate, alias, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    public static PubgFrameOption? FindFrame(string? label)
    {
        if (string.IsNullOrWhiteSpace(label)) return null;
        var v = label.Trim();
        if (string.Equals(v, "Auto", StringComparison.OrdinalIgnoreCase)) return null;
        foreach (var o in FrameRates)
        {
            if (Matches(v, o.Label, o.Aliases)) return o;
            if (v.Equals("60 FPS", StringComparison.OrdinalIgnoreCase) && o.Value == 4) return o;
            if (v.Equals("90 FPS", StringComparison.OrdinalIgnoreCase) && o.Value == 6) return o;
            if (v.Equals("120 FPS", StringComparison.OrdinalIgnoreCase) && o.Value == 8) return o;
        }
        return null;
    }

    public static PubgQualityOption? FindQuality(string? label)
    {
        if (string.IsNullOrWhiteSpace(label)) return null;
        var v = label.Trim();
        if (string.Equals(v, "Auto", StringComparison.OrdinalIgnoreCase)) return null;
        foreach (var o in Qualities)
        {
            if (Matches(v, o.Label, string.Empty)) return o;
            if (v.Equals("Super Smooth", StringComparison.OrdinalIgnoreCase) && o.Value == 1) return o;
            if (v.Equals("Ultra HDR", StringComparison.OrdinalIgnoreCase) && o.Value == 6) return o;
            if (v.Equals("Ultra HD", StringComparison.OrdinalIgnoreCase) && o.Value == 6) return o;
        }
        return null;
    }

    /// <summary>Canonical DisplayProfile/request target string for a numeric quality tier.</summary>
    public static string CanonicalQualityTarget(int value) => value switch
    {
        1 => "Super Smooth",
        2 => "Smooth",
        3 => "Balanced",
        4 => "HD",
        5 => "HDR",
        6 => "Ultra HDR",
        7 => "Extreme HDR",
        _ => "Auto"
    };

    /// <summary>Canonical DisplayProfile/request target string for a numeric frame-rate tier.</summary>
    public static string CanonicalFrameTarget(int value) => value switch
    {
        2 => "Power Saving",
        3 => "Medium",
        4 => "High",
        5 => "Ultra",
        6 => "Extreme",
        7 => "Extreme+",
        8 => "Ultra Extreme",
        _ => "Auto"
    };

    /// <summary>Menu label shown in the PUBG Graphics 2×2 pickers for a numeric tier.</summary>
    public static string MenuQualityLabel(int value) => Qualities.FirstOrDefault(q => q.Value == value)?.Label ?? value.ToString();
    public static string MenuFrameLabel(int value) => FrameRates.FirstOrDefault(f => f.Value == value)?.Label ?? value.ToString();

    /// <summary>Default frame tier for an emulator FPS cap (used only to pre-fill the UI pickers).</summary>
    public static int FrameValueForCap(int fps) => fps switch
    {
        >= 120 => 8,
        >= 90 => 6,
        >= 60 => 4,
        _ => 2
    };

    public static bool IsInRange(int quality, int frameRate) =>
        quality is >= 1 and <= 7 && frameRate is >= 2 and <= 8;

    /// <summary>Advisory compatibility warnings for a quality + frame-rate combination. Never blocks a valid in-range pair.</summary>
    public static List<string> CompatibilityWarnings(int quality, int frameRate, int emulatorFpsCap, bool emulatorVulkan)
    {
        var warnings = new List<string>();
        if (!IsInRange(quality, frameRate))
        {
            warnings.Add("Out-of-range graphics/frame tier (quality 1-7, frame rate 2-8).");
            return warnings;
        }
        if (quality >= 6 && !emulatorVulkan)
            warnings.Add($"{Qualities.First(q => q.Value == quality).Label} is only available in PUBG when the render API is Vulkan (currently not verified as Vulkan).");
        if (quality >= 6)
            warnings.Add("HDR+ availability also depends on the Device Profile PUBG detects; a flagship profile is recommended.");
        var targetFps = frameRate switch { 8 => 120, 7 => 90, 6 => 90, 5 => 60, 4 => 60, _ => 30 };
        if (emulatorFpsCap < targetFps)
            warnings.Add($"In-game frame tier '{FrameRates.First(f => f.Value == frameRate).Label}' targets about {targetFps} FPS but the emulator FPS cap is {emulatorFpsCap}.");
        if (frameRate >= 7 && quality >= 6)
            warnings.Add("Extreme HDR + Ultra Extreme is the heaviest combination; expect lower FPS and more heat on mid-range GPUs.");
        return warnings;
    }
}

public sealed class PubgSaveValues
{
    public int LobbyFps { get; init; }
    public int BattleFps { get; init; }
    public int LobbyQuality { get; init; }
    public int BattleQuality { get; init; }
    public bool AutoAdapts { get; init; }
    public bool HasSeparateConfig { get; init; }

    public string QualityLabel(int v) => PubgGraphicsTierCatalog.Qualities.FirstOrDefault(q => q.Value == v)?.Label ?? $"Unknown ({v})";
    public string FrameLabel(int v) => PubgGraphicsTierCatalog.FrameRates.FirstOrDefault(f => f.Value == v)?.Label ?? $"Unknown ({v})";
    public override string ToString() =>
        $"LobbyFPS={LobbyFps}, BattleFPS={BattleFps}, LobbyQuality={LobbyQuality}, BattleQuality={BattleQuality}, AutoAdapt={AutoAdapts}";
}

public sealed class PubgSavePatchResult
{
    public bool Ok { get; init; }
    public string Error { get; init; } = string.Empty;
    public byte[] Data { get; init; } = [];
    public List<string> Changes { get; init; } = [];
}

/// <summary>
/// Clean-room reader/patcher for PUBG Mobile's UE4 GVAS save (Active.sav). It only locates the
/// exact UE4 tagged-property records for the four graphics IntProperties (and the optional
/// DeviceAutoAdaptEX BoolProperty) and rewrites the 4-byte values in place, preserving every
/// other byte of the file. No offsets are hard-coded, so it works across save sizes.
/// </summary>
public static class PubgSaveCodec
{
    public const int CurrentSchema = 1;

    private static bool HasGvasMagic(byte[] data) =>
        data.Length >= 4 && data[0] == (byte)'G' && data[1] == (byte)'V' && data[2] == (byte)'A' && data[3] == (byte)'S';

    public static bool IsGvas(byte[] data) => data.Length >= 8 && HasGvasMagic(data);

    private static string DescribeNonGvas(byte[] data) =>
        HasGvasMagic(data) && data.Length < 8
            ? $"Active.sav is truncated ({data.Length} bytes — only the GVAS header is present)."
            : "Not a GVAS save file.";

    public static bool TryRead(byte[] data, out PubgSaveValues? values, out string error)
    {
        values = null;
        error = string.Empty;
        if (!IsGvas(data))
        {
            error = DescribeNonGvas(data);
            return false;
        }
        if (!TryLocateInt(data, "LobbyFPS", out var lobbyFps, out error) ||
            !TryLocateInt(data, "BattleFPS", out var battleFps, out error) ||
            !TryLocateInt(data, "LobbyRenderQuality", out var lobbyQ, out error) ||
            !TryLocateInt(data, "BattleRenderQuality", out var battleQ, out error))
            return false;

        var autoAdapt = false;
        if (TryLocateBool(data, "DeviceAutoAdaptEX", out var aaOffset))
            autoAdapt = data[aaOffset] != 0;
        var separate = TryLocateBool(data, "HasGraphicsSeparateConfig", out var sepOffset) && data[sepOffset] != 0;

        values = new PubgSaveValues
        {
            LobbyFps = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(lobbyFps, 4)),
            BattleFps = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(battleFps, 4)),
            LobbyQuality = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(lobbyQ, 4)),
            BattleQuality = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(battleQ, 4)),
            AutoAdapts = autoAdapt,
            HasSeparateConfig = separate
        };
        return true;
    }

    public static PubgSavePatchResult Patch(byte[] original, int? lobbyFps, int? battleFps, int? lobbyQuality, int? battleQuality, bool clearAutoAdapt = true)
    {
        if (!IsGvas(original))
            return new PubgSavePatchResult { Ok = false, Error = DescribeNonGvas(original) };
        if (!TryRead(original, out _, out var readError))
            return new PubgSavePatchResult { Ok = false, Error = readError };

        foreach (var (name, val) in new[] { ("LobbyFPS", lobbyFps), ("BattleFPS", battleFps) })
            if (val.HasValue && val.Value is < 2 or > 8)
                return new PubgSavePatchResult { Ok = false, Error = $"{name} value {val} is outside the verified PUBG range 2-8." };
        foreach (var (name, val) in new[] { ("LobbyRenderQuality", lobbyQuality), ("BattleRenderQuality", battleQuality) })
            if (val.HasValue && val.Value is < 1 or > 7)
                return new PubgSavePatchResult { Ok = false, Error = $"{name} value {val} is outside the PUBG range 1-7." };

        var data = (byte[])original.Clone();
        var changes = new List<string>();
        if (!PatchInt(data, "LobbyFPS", lobbyFps, changes, out readError) ||
            !PatchInt(data, "BattleFPS", battleFps, changes, out readError) ||
            !PatchInt(data, "LobbyRenderQuality", lobbyQuality, changes, out readError) ||
            !PatchInt(data, "BattleRenderQuality", battleQuality, changes, out readError))
            return new PubgSavePatchResult { Ok = false, Error = readError };

        if (clearAutoAdapt && changes.Count > 0 && TryLocateBool(data, "DeviceAutoAdaptEX", out var aa) && data[aa] == 1)
        {
            data[aa] = 0;
            changes.Add("DeviceAutoAdaptEX: 1 -> 0");
        }

        return new PubgSavePatchResult { Ok = true, Data = data, Changes = changes };
    }

    private static bool PatchInt(byte[] data, string name, int? requested, List<string> changes, out string error)
    {
        error = string.Empty;
        if (!requested.HasValue) return true;
        if (!TryLocateInt(data, name, out var offset, out error)) return false;
        var current = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(offset, 4));
        if (current != requested.Value)
        {
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(offset, 4), requested.Value);
            changes.Add($"{name}: {current} -> {requested.Value}");
        }
        return true;
    }

    private static bool TryLocateInt(byte[] data, string name, out int valueOffset, out string error)
    {
        valueOffset = -1;
        error = string.Empty;
        if (!TryLocate(data, name, "IntProperty\0"u8, 9, out valueOffset, out error))
            return false;
        if (valueOffset + 4 > data.Length)
        {
            error = $"{name}: value extends past end of file.";
            return false;
        }
        return true;
    }

    private static bool TryLocateBool(byte[] data, string name, out int valueOffset)
    {
        return TryLocate(data, name, "BoolProperty\0"u8, 8, out valueOffset, out _) && valueOffset < data.Length;
    }

    private static bool TryLocate(byte[] data, string name, ReadOnlySpan<byte> typeName, int tailBytes, out int valueOffset, out string error)
    {
        valueOffset = -1;
        error = string.Empty;
        var nameBytes = Encoding.ASCII.GetBytes(name + "\0");
        var pattern = new byte[4 + nameBytes.Length + 4 + typeName.Length + tailBytes];
        BinaryPrimitives.WriteInt32LittleEndian(pattern, nameBytes.Length);
        nameBytes.CopyTo(pattern, 4);
        BinaryPrimitives.WriteInt32LittleEndian(pattern.AsSpan(4 + nameBytes.Length), typeName.Length);
        typeName.CopyTo(pattern.AsSpan(8 + nameBytes.Length));
        if (tailBytes == 9)
            BinaryPrimitives.WriteInt32LittleEndian(pattern.AsSpan(pattern.Length - 9), 4);

        var span = data.AsSpan();
        var idx = span.IndexOf(pattern);
        if (idx < 0)
        {
            // Distinguish "property never saved" from "unsupported layout".
            if (Encoding.ASCII.GetString(data).Contains(name + "\0", StringComparison.Ordinal))
            {
                error = $"{name}: property found but its layout is not a supported IntProperty/BoolProperty (unexpected save format).";
                return false;
            }
            error = $"{name}: PUBG has not saved this setting on this install yet.";
            return false;
        }
        var end = idx + pattern.Length;
        if (span[(idx + 1)..].IndexOf(pattern) >= 0)
        {
            error = $"{name}: multiple identical property records found; refusing an ambiguous edit.";
            return false;
        }
        if (end > data.Length)
        {
            error = $"{name}: property record truncated.";
            return false;
        }
        valueOffset = end;
        return true;
    }
}
