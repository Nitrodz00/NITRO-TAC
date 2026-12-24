using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using NitroTac.Core.Models;

namespace NitroTac.Core.Services;

public sealed record KeymapTemplatePoint(
    int Index,
    string Tag,
    string ItemName,
    string Description,
    double X,
    double Y,
    string KeyLabel,
    string ActionName);

public sealed record KeymapPointOverride(int Index, double X, double Y);

public sealed record KeymapProfileApplyResult(
    bool Success,
    bool GameLoopApplied,
    bool AspectApplied,
    string SolutionId,
    string SolutionName,
    string Message,
    int PinCount);

public sealed record KeymapProfileRestoreResult(bool Success, string Message);

/// <summary>
/// Transforms the ready GL FINAL keymap XML for any perspective canvas. 16:9 is an exact
/// identity transform. Narrower canvases (iPad 4:3 and in-between aspects) use a calibrated
/// per-key layout measured from a live 4:3 GameLoop capture; only the keys whose HUD controls
/// really move on iPad are shifted and everything else keeps its GL FINAL position. Wider
/// canvases keep the horizontal spread on X only.
/// </summary>
public static class GameLoopKeymapTransform
{
    public const string BaseSolutionId = "1797819363767";
    public const double ReferenceAspect = 16.0 / 9.0;
    public const double FourThreeAspect = 4.0 / 3.0;
    public const int MappingVersion = 2;

    private const double NestedShiftRadius = 0.15;

    /// <summary>
    /// Calibrated 4:3 displacement per top-level element index, measured from a live 1440×1080
    /// GameLoop capture. GameLoop draws a key at its stored point (top-left of the key slot, or
    /// the control centre for WASD and the fire button) and injects the touch at the slot centre,
    /// so each shift moves the control centre onto the live HUD icon. Unlisted keys keep identity.
    /// Tab and I are anchored on their "Backpage" switch point: that is the point GameLoop uses
    /// in the normal HUD (the visible Tab badge is drawn from it, not from the outer point).
    /// </summary>
    private static readonly Dictionary<int, (double Dx, double Dy)> CalibratedShift43 = new()
    {
        [35] = (+0.014041, -0.002220), // LMB fire → live fire button centre (73, 550)
        [27] = (-0.008483, +0.098888), // Q lean left → peek-left icon (146, 707)
        [19] = (-0.013451, +0.098888), // E lean right → peek-right icon (225, 707)
        [34] = (+0.034665, +0.000700), // WASD joystick centre (256.5, 848)
        [29] = (-0.008990, +0.007753), // V view switch → FPP icon (270, 993)
        [3]  = (-0.033436, +0.009008), // Tab backpack (Backpage point) → backpack icon (70, 1024)
        [23] = (-0.024617, +0.009934), // I backpack (Backpage point) → backpack icon (70, 1024)
        [30] = (-0.006248, -0.000008), // Z prone → prone icon (1361, 1041)
        [25] = (-0.006248, -0.000008), // L prone → prone icon (1361, 1041)
        [7]  = (-0.022054, +0.037875), // Space jump → jump icon (1396, 896)
        [6]  = (-0.006459, -0.031912), // Esc settings → gear icon (1278, 24)
        [43] = (+0.009261, -0.036745), // T broadcast → speaker icon (1277, 80)
        [44] = (+0.006786, -0.087632), // Y voice → mic icon (1277, 116)
        [33] = (-0.017056, -0.132052), // = sprint → running-man icon (1235, 117.5)
        [31] = (+0.074030, +0.029167), // F4 emote → emote icon (1233, 80)
    };

    /// <summary>Anchor bases that differ from the outer element point (Tab/I use the Backpage switch point).</summary>
    private static readonly Dictionary<int, (double X, double Y)> AnchorBase43 = new()
    {
        [3] = (0.063714, 0.926177),
        [23] = (0.063714, 0.926177),
    };

    public const string ModeKey = "keymap_mode.unlogin.com.tencent.ig.5";
    public const string LastModeKey = "lastmodeid.unlogin.com.tencent.ig";
    public const string KeymapDataKeyPrefix = "keymap_data.unlogin.com.tencent.ig.5.";

    private const string TopLevelPattern = @"<(KeyMapping|KeyMappingEx)\b(?:[^>]*?/>|[^>]*?>.*?</\1>)";

    private static readonly Regex TriggerOffsetAttr = new(@"\s+RawInputOffset\s*=\s*""[^""]*""", RegexOptions.Compiled);
    private static readonly Regex CoordinateAttr = new(@"\b(Point_X|Point_Y|Click_X|Click_Y)=""([^""]*)""", RegexOptions.Compiled);
    private static readonly Regex AnyCoordinateAttr = new(@"\b(Point_X|Point_Y|Click_X|Click_Y)=""(?:[^""]*)""", RegexOptions.Compiled);

    /// <summary>
    /// True when the XML stored in Configs.db still represents the intended keymap. GameLoop's
    /// third-party DB triggers (glsuite/xdperf) inject extra attributes such as
    /// RawInputOffset="0.000000" after insert/update, so raw string equality reports a false
    /// failure even though every coordinate and key was written correctly.
    /// </summary>
    public static bool IsStoredEquivalent(string? stored, string? expected)
    {
        if (string.IsNullOrWhiteSpace(stored) || string.IsNullOrWhiteSpace(expected)) return false;
        if (string.Equals(stored, expected, StringComparison.Ordinal)) return true;

        var a = TriggerOffsetAttr.Replace(stored, string.Empty);
        var b = TriggerOffsetAttr.Replace(expected, string.Empty);
        if (string.Equals(a, b, StringComparison.Ordinal)) return true;

        var headerA = Regex.Match(a, @"<KeyMapSolution\b[^>]*>");
        var headerB = Regex.Match(b, @"<KeyMapSolution\b[^>]*>");
        if (!headerA.Success || !headerB.Success) return false;
        if (!string.Equals(headerA.Value, headerB.Value, StringComparison.Ordinal)) return false;

        var elementsA = Regex.Matches(a, TopLevelPattern, RegexOptions.Singleline);
        var elementsB = Regex.Matches(b, TopLevelPattern, RegexOptions.Singleline);
        if (elementsA.Count != elementsB.Count) return false;
        for (var i = 0; i < elementsA.Count; i++)
        {
            if (!ElementEquivalent(elementsA[i].Value, elementsB[i].Value)) return false;
        }
        return true;
    }

    private static bool ElementEquivalent(string a, string b)
    {
        if (string.Equals(a, b, StringComparison.Ordinal)) return true;
        var restA = AnyCoordinateAttr.Replace(a, m => m.Groups[1].Value + "=\"\"");
        var restB = AnyCoordinateAttr.Replace(b, m => m.Groups[1].Value + "=\"\"");
        if (!string.Equals(restA, restB, StringComparison.Ordinal)) return false;

        var coordsA = CoordinateAttr.Matches(a);
        var coordsB = CoordinateAttr.Matches(b);
        if (coordsA.Count != coordsB.Count) return false;
        for (var i = 0; i < coordsA.Count; i++)
        {
            if (!double.TryParse(coordsA[i].Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var va) ||
                !double.TryParse(coordsB[i].Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var vb))
                return false;
            if (Math.Abs(va - vb) > 1e-6) return false;
        }
        return true;
    }

    public static string? ResolveBaseKeymapPath(string? explicitPath = null)
    {
        if (!string.IsNullOrWhiteSpace(explicitPath) && File.Exists(explicitPath)) return explicitPath;

        var user = GameLoopKeymapImportService.FindReadyKeymapFile();
        if (!string.IsNullOrWhiteSpace(user) && File.Exists(user)) return user;

        var bundled = Path.Combine(AppContext.BaseDirectory, "Assets", "Keymaps",
            GameLoopKeymapImportService.BundledKeymapFileName);
        if (File.Exists(bundled)) return bundled;

        foreach (var start in new[] { AppContext.BaseDirectory, Environment.CurrentDirectory })
        {
            var dir = new DirectoryInfo(start);
            for (var i = 0; i < 8 && dir != null; i++, dir = dir.Parent)
            {
                var candidate = Path.Combine(dir.FullName, "src", "NitroTac.App", "Assets", "Keymaps",
                    GameLoopKeymapImportService.BundledKeymapFileName);
                if (File.Exists(candidate)) return candidate;
            }
        }
        return null;
    }

    public static GameLoopKeymapImportService.ParsedKeymap LoadTemplate(string? explicitPath = null)
    {
        var path = ResolveBaseKeymapPath(explicitPath);
        if (path == null)
            throw new FileNotFoundException("Ready keymap template not found (Assets/Keymaps).");
        return GameLoopKeymapImportService.ParseKeymapFile(path);
    }

    /// <summary>
    /// Legacy horizontal mapping (MappingVersion 0/1): squeezed interior keys toward the centre
    /// on narrower canvases and spread them outward on wider ones. 16:9 is identity. Kept for
    /// rebasing previously saved layouts; new layouts use <see cref="MapPoint"/> instead.
    /// </summary>
    public static double LegacyMapX(double x, double aspect)
    {
        if (x <= 0 || x >= 1) return x;
        if (aspect <= 0) return x;
        var k = Math.Clamp(ReferenceAspect / aspect, 0.70, 1.40);
        if (Math.Abs(k - 1.0) < 1e-9) return x;
        var d = x <= 0.5 ? x : 1 - x;
        var weight = 1 - d / 0.5;
        var factor = 1 + (k - 1) * weight;
        var mapped = x <= 0.5 ? x * factor : 1 - (1 - x) * factor;
        return Math.Clamp(mapped, 0.004, 0.996);
    }

    /// <summary>
    /// Horizontal spread for ultrawide canvases only. 16:9 and narrower canvases do not squeeze
    /// X globally any more — narrow layouts are calibrated per key in <see cref="MapPoint"/>.
    /// </summary>
    public static double MapX(double x, double aspect)
    {
        if (aspect <= ReferenceAspect) return x;
        return LegacyMapX(x, aspect);
    }

    /// <summary>How strongly the calibrated 4:3 layout applies at this aspect (0 at 16:9, 1 at 4:3 and narrower).</summary>
    public static double AspectBlend(double aspect)
    {
        if (aspect <= 0 || aspect >= ReferenceAspect) return 0;
        if (aspect <= FourThreeAspect) return 1;
        return Math.Clamp((ReferenceAspect - aspect) / (ReferenceAspect - FourThreeAspect), 0, 1);
    }

    private static (double X, double Y) ElementShift(int index, double aspect)
    {
        var t = AspectBlend(aspect);
        if (t <= 0 || !CalibratedShift43.TryGetValue(index, out var shift)) return (0, 0);
        return (shift.Dx * t, shift.Dy * t);
    }

    /// <summary>
    /// Maps a normalized base point of element <paramref name="index"/> onto the target aspect.
    /// 16:9 is exact identity; ultrawide spreads X only; narrower canvases blend the calibrated
    /// 4:3 layout by aspect so the iPad map matches the live HUD.
    /// </summary>
    public static (double X, double Y) MapPoint(int index, double x, double y, double aspect)
    {
        if (aspect > ReferenceAspect + 0.005)
            return (MapX(x, aspect), Math.Clamp(y, 0.004, 0.996));
        var (sx, sy) = ElementShift(index, aspect);
        return (Math.Clamp(x + sx, 0.004, 0.996), Math.Clamp(y + sy, 0.004, 0.996));
    }

    public static string SolutionIdFor(PerspectiveAspectProfile profile)
    {
        var key = PerspectiveProfileCatalog.StorageKey(profile);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes("nitrotac-keymap:" + key));
        var value = BitConverter.ToUInt64(hash, 0) % 900_000_000UL + 1_790_000_000_000UL;
        var id = value.ToString(CultureInfo.InvariantCulture);
        if (id == BaseSolutionId) id = (value + 1).ToString(CultureInfo.InvariantCulture);
        return id;
    }

    public static string SolutionNameFor(PerspectiveAspectProfile profile) =>
        $"GL FINAL {profile.Width}x{profile.Height}";

    public static IReadOnlyList<KeymapTemplatePoint> ExtractPoints(string baseSolutionXml)
    {
        var list = new List<KeymapTemplatePoint>();
        var index = 0;
        foreach (Match match in Regex.Matches(baseSolutionXml, TopLevelPattern, RegexOptions.Singleline))
        {
            var element = match.Value;
            var openEnd = element.IndexOf('>');
            var head = openEnd >= 0 ? element[..(openEnd + 1)] : element;
            var itemName = ReadAttr(head, "ItemName") ?? string.Empty;
            var description = ReadAttr(head, "Description") ?? string.Empty;
            var x = ReadDouble(head, "Point_X");
            var y = ReadDouble(head, "Point_Y");
            list.Add(new KeymapTemplatePoint(index, match.Groups[1].Value, itemName, description, x, y,
                KeyLabelFor(itemName), ActionFor(itemName, description)));
            index++;
        }
        return list;
    }

    public static string KeyLabelFor(string? itemName)
    {
        var name = (itemName ?? string.Empty).Trim();
        return name switch
        {
            "Left Mouse Button" => "LMB",
            "Right Mouse Button" => "RMB",
            "Middle Mouse Button" => "MMB",
            "Scroll Wheel" => "SW",
            "Wheel Zoom" => "WZ",
            "Unknown+Unknown" => "??",
            "Space" => "SPC",
            "Shift" => "SHF",
            "Ctrl" => "CTL",
            "Caps" => "CAPS",
            "Esc" => "ESC",
            "Tab" => "TAB",
            "Alt" => "ALT",
            "Drive" => "DRV",
            "WASD" => "WASD",
            "" => "?",
            _ => name.Length <= 5 ? name.ToUpperInvariant() : name[..3].ToUpperInvariant()
        };
    }

    private static string ActionFor(string itemName, string description)
    {
        if (string.IsNullOrWhiteSpace(description)) return itemName;
        if (description.Contains("Letter Key", StringComparison.OrdinalIgnoreCase) ||
            description.Contains("字母键", StringComparison.Ordinal))
            return itemName;
        return $"{itemName} — {description}";
    }

    public static IReadOnlyList<KeymapPointOverride> ToOverrides(KeymapLayout defaultLayout, KeymapLayout customLayout)
    {
        var result = new List<KeymapPointOverride>();
        if (customLayout?.Bindings == null || customLayout.Bindings.Count == 0) return result;

        var defaultById = new Dictionary<string, KeyBindingPin>(StringComparer.Ordinal);
        foreach (var pin in defaultLayout.Bindings)
            defaultById[pin.Id] = pin;

        var sameOrder = defaultLayout.Bindings.Count == customLayout.Bindings.Count;
        for (var i = 0; i < customLayout.Bindings.Count; i++)
        {
            var userPin = customLayout.Bindings[i];
            KeyBindingPin? defaultPin = null;
            if (!string.IsNullOrEmpty(userPin.Id) && defaultById.TryGetValue(userPin.Id, out var found))
                defaultPin = found;
            else if (sameOrder)
                defaultPin = defaultLayout.Bindings[i];
            if (defaultPin == null) continue;

            var dx = userPin.XPercent - defaultPin.XPercent;
            var dy = userPin.YPercent - defaultPin.YPercent;
            if (Math.Abs(dx) < 0.05 && Math.Abs(dy) < 0.05) continue;
            if (!int.TryParse(defaultPin.Id.TrimStart('p'), NumberStyles.Integer, CultureInfo.InvariantCulture, out var index))
                continue;

            result.Add(new KeymapPointOverride(
                index,
                Math.Clamp(userPin.XPercent, 0.5, 99.5) / 100.0,
                Math.Clamp(userPin.YPercent, 0.5, 99.5) / 100.0));
        }
        return result;
    }

    public static string TransformSolution(
        string baseSolutionXml,
        PerspectiveAspectProfile profile,
        IReadOnlyList<KeymapPointOverride>? overrides,
        out string solutionId,
        out string solutionName)
    {
        var id = SolutionIdFor(profile);
        var name = SolutionNameFor(profile);
        solutionId = id;
        solutionName = name;
        var aspect = profile.Aspect;

        var openMatch = Regex.Match(baseSolutionXml, @"<KeyMapSolution\b[^>]*>");
        if (!openMatch.Success) return baseSolutionXml;

        var newOpen = openMatch.Value;
        newOpen = Regex.Replace(newOpen, @"SolutionID=""[^""]*""",
            _ => $"SolutionID=\"{{&quot;id&quot;:&quot;{id}&quot;,&quot;type&quot;:0}}\"");
        newOpen = Regex.Replace(newOpen, @"SolutionName=""[^""]*""",
            _ => $"SolutionName=\"{name}\"");

        var withHeader = string.Concat(
            baseSolutionXml.AsSpan(0, openMatch.Index),
            newOpen,
            baseSolutionXml.AsSpan(openMatch.Index + openMatch.Length));

        var overrideByIndex = new Dictionary<int, KeymapPointOverride>();
        if (overrides != null)
            foreach (var o in overrides) overrideByIndex[o.Index] = o;

        var index = -1;
        return Regex.Replace(withHeader, TopLevelPattern, match =>
        {
            index++;
            overrideByIndex.TryGetValue(index, out var ov);
            return TransformElement(match.Value, index, aspect, ov);
        }, RegexOptions.Singleline);
    }

    private static string TransformElement(string element, int index, double aspect, KeymapPointOverride? ov)
    {
        var openEnd = element.IndexOf('>');
        var headEnd = openEnd >= 0 ? openEnd : element.Length;
        var baseX = ReadDouble(element[..headEnd], "Point_X");
        var baseY = ReadDouble(element[..headEnd], "Point_Y");
        var (mappedX, mappedY) = MapPoint(index, baseX, baseY, aspect);
        var dx = ov != null ? ov.X - mappedX : 0.0;
        var dy = ov != null ? ov.Y - mappedY : 0.0;
        var isWide = aspect > ReferenceAspect + 0.005;
        var (shiftX, shiftY) = ElementShift(index, aspect);
        var (anchorX, anchorY) = AnchorBase43.TryGetValue(index, out var anchor) ? anchor : (baseX, baseY);

        var matches = Regex.Matches(element, @"\b(Point_X|Point_Y|Click_X|Click_Y)=""([^""]*)""");
        if (matches.Count > 0)
        {
            var sb = new StringBuilder(element.Length + 256);
            var cursor = 0;
            for (var i = 0; i < matches.Count; i++)
            {
                var m = matches[i];
                var attr = m.Groups[1].Value;
                string? replacement = null;
                var advanceTo = m.Index + m.Length;

                var isXAttr = attr.EndsWith("_X", StringComparison.Ordinal);
                Match? ym = null;
                if (isXAttr && i + 1 < matches.Count &&
                    matches[i + 1].Groups[1].Value == (attr == "Point_X" ? "Point_Y" : "Click_Y"))
                    ym = matches[i + 1];

                if (ym != null &&
                    double.TryParse(m.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var vx) &&
                    double.TryParse(ym.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var vy) &&
                    vx >= 0 && vx <= 1 && vy >= 0 && vy <= 1)
                {
                    double nx, ny;
                    if (m.Index < headEnd && attr == "Point_X")
                    {
                        // The element's own point: calibrated target (+ user override delta).
                        nx = mappedX + dx;
                        ny = mappedY + dy;
                    }
                    else
                    {
                        // Switch-operation / MultiPoint children and Click_* attributes. Children close
                        // to the anchor follow the element's calibrated shift; far-away children keep
                        // their base position, and only a user override moves them with the key.
                        var near = attr == "Click_X" ||
                                   (Math.Abs(vx - anchorX) <= NestedShiftRadius && Math.Abs(vy - anchorY) <= NestedShiftRadius);
                        if (isWide)
                        {
                            nx = MapX(vx, aspect) + dx;
                            ny = vy + dy;
                        }
                        else
                        {
                            nx = vx + (near ? shiftX : 0) + dx;
                            ny = vy + (near ? shiftY : 0) + dy;
                        }
                    }
                    nx = Math.Clamp(nx, 0.004, 0.996);
                    ny = Math.Clamp(ny, 0.004, 0.996);
                    sb.Append(element, cursor, m.Index - cursor);
                    sb.Append(attr).Append("=\"").Append(nx.ToString("0.000000", CultureInfo.InvariantCulture)).Append('"');
                    sb.Append(element, m.Index + m.Length, ym.Index - (m.Index + m.Length));
                    sb.Append(ym.Groups[1].Value).Append("=\"").Append(ny.ToString("0.000000", CultureInfo.InvariantCulture)).Append('"');
                    cursor = ym.Index + ym.Length;
                    i++;
                    continue;
                }

                if (double.TryParse(m.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) &&
                    v >= 0 && v <= 1)
                {
                    double mapped;
                    if (m.Index < headEnd && attr is "Point_X" or "Point_Y")
                        mapped = (attr == "Point_X" ? mappedX : mappedY) + (isXAttr ? dx : dy);
                    else if (isWide)
                        mapped = (isXAttr ? MapX(v, aspect) : v) + (isXAttr ? dx : dy);
                    else
                        mapped = v + (isXAttr ? dx : dy);
                    mapped = Math.Clamp(mapped, 0.004, 0.996);
                    replacement = $"{attr}=\"{mapped.ToString("0.000000", CultureInfo.InvariantCulture)}\"";
                }

                sb.Append(element, cursor, m.Index - cursor);
                sb.Append(replacement ?? element.Substring(m.Index, advanceTo - m.Index));
                cursor = advanceTo;
            }
            sb.Append(element, cursor, element.Length - cursor);
            element = sb.ToString();
        }

        element = Regex.Replace(element, @"MacroInst=""([^""]*)""", m =>
        {
            var updated = Regex.Replace(m.Groups[1].Value, @"(-?\d+(?:\.\d+)?),(-?\d+(?:\.\d+)?)", pm =>
            {
                if (!double.TryParse(pm.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ||
                    !double.TryParse(pm.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var y))
                    return pm.Value;
                if (x < 0 || x > 1 || y < 0 || y > 1) return pm.Value;
                var nx = Math.Clamp(MapX(x, aspect) + dx, 0.004, 0.996);
                var ny = Math.Clamp(y + dy, 0.004, 0.996);
                return $"{nx.ToString("0.000000", CultureInfo.InvariantCulture)},{ny.ToString("0.000000", CultureInfo.InvariantCulture)}";
            });
            return $"MacroInst=\"{updated}\"";
        });

        element = Regex.Replace(element, @"KeyMouseSlidePoints=""([^""]*)""", m =>
        {
            var updated = Regex.Replace(m.Groups[1].Value, @"\((-?\d+(?:\.\d+)?),(-?\d+(?:\.\d+)?),(-?\d+(?:\.\d+)?)\)", pm =>
            {
                if (!double.TryParse(pm.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ||
                    !double.TryParse(pm.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var y))
                    return pm.Value;
                if (x < 0 || x > 1 || y < 0 || y > 1) return pm.Value;
                var nx = Math.Clamp(MapX(x, aspect) + dx, 0.004, 0.996);
                var ny = Math.Clamp(y + dy, 0.004, 0.996);
                return $"({nx.ToString("0.000000", CultureInfo.InvariantCulture)},{ny.ToString("0.000000", CultureInfo.InvariantCulture)},{pm.Groups[3].Value})";
            });
            return $"KeyMouseSlidePoints=\"{updated}\"";
        });

        return element;
    }

    internal static string? ReadAttr(string head, string name)
    {
        var m = Regex.Match(head, $@"\b{Regex.Escape(name)}=""([^""]*)""");
        return m.Success ? m.Groups[1].Value : null;
    }

    internal static double ReadDouble(string head, string name)
    {
        var raw = ReadAttr(head, name);
        return raw != null && double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
    }
}

/// <summary>
/// Applies a ready perspective profile to GameLoop: transforms the GL FINAL keymap XML for the
/// profile canvas, upserts it into Configs.db, points the active keymap solution at it, and sets
/// only the emulator aspect preset when GameLoop supports that aspect. Render resolution, clarity,
/// frame rate, graphics quality and PUBG save data are never touched here.
/// </summary>
public sealed class GameLoopKeymapProfileService
{
    private readonly string _dbPath;
    private readonly string _dataDir;
    private readonly string? _baseKeymapFile;

    private string BackupPath => Path.Combine(_dataDir, "keymap_gameloop_original.json");
    private string AppliedPath => Path.Combine(_dataDir, "keymap_applied_profile.json");

    public GameLoopKeymapProfileService(string? dbPath = null, string? dataDir = null, string? baseKeymapFile = null)
    {
        _dbPath = dbPath ?? GameLoopConfigsDbService.DefaultDbPath;
        _dataDir = dataDir ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NITRO_TAC");
        _baseKeymapFile = baseKeymapFile;
    }

    public bool HasOriginalBackup => File.Exists(BackupPath);

    public string? ReadAppliedProfileId()
    {
        try
        {
            if (!File.Exists(AppliedPath)) return null;
            var node = JsonNode.Parse(File.ReadAllText(AppliedPath))?.AsObject();
            return node?["profileId"]?.GetValue<string>();
        }
        catch
        {
            return null;
        }
    }

    public KeymapProfileApplyResult Apply(PerspectiveAspectProfile profile, KeymapLayout? customLayout = null, bool enforceWriteGate = false)
    {
        GameLoopKeymapImportService.ParsedKeymap template;
        try
        {
            template = GameLoopKeymapTransform.LoadTemplate(_baseKeymapFile);
        }
        catch (Exception ex)
        {
            return new KeymapProfileApplyResult(false, false, false, "", "", ex.Message, 0);
        }
        if (string.IsNullOrEmpty(template.SolutionXml))
            return new KeymapProfileApplyResult(false, false, false, "", "", "Ready keymap template could not be parsed.", 0);

        var defaultLayout = PerspectiveKeymapCatalog.CreateReady(profile, template);
        var overrides = customLayout != null ? GameLoopKeymapTransform.ToOverrides(defaultLayout, customLayout) : [];
        var solutionId = GameLoopKeymapTransform.SolutionIdFor(profile);
        var solutionName = GameLoopKeymapTransform.SolutionNameFor(profile);
        var transformed = GameLoopKeymapTransform.TransformSolution(
            template.SolutionXml, profile, overrides, out solutionId, out solutionName);
        var pinCount = defaultLayout.Bindings.Count;

        if (!File.Exists(_dbPath))
        {
            return new KeymapProfileApplyResult(false, false, false, solutionId, solutionName,
                "GameLoop Configs.db not found — profile saved locally only.", pinCount);
        }

        if (enforceWriteGate)
        {
            var gate = GameLoopWriteGuard.EnsureReadyForDbWrite(_dbPath, closeIfRunning: true);
            if (!gate.Ready)
            {
                DiagnosticLogger.Log("KeymapProfile", "Write gate blocked: " + gate.Note);
                return new KeymapProfileApplyResult(false, false, false, solutionId, solutionName, gate.Note, pinCount);
            }
        }

        // MEDIUM-02 schema gate: refuse keymap-profile writes into an unknown/foreign Configs.db generation.
        var schema = new GameLoopConfigsDbService(_dbPath).PreflightSchemaCheck(requireKeymapTables: true);
        if (!schema.Ok)
        {
            DiagnosticLogger.Log("KeymapProfile", schema.Error);
            return new KeymapProfileApplyResult(false, false, false, solutionId, solutionName, schema.Error, pinCount);
        }

        var aspectId = profile.GameLoopAspectId;
        var aspectRequested = aspectId != null;
        var (aspectInt, userSelectAspect) = aspectRequested
            ? GameLoopDisplayMapping.AspectFor(aspectId)
            : (5, false);

        try
        {
            new GameLoopConfigsDbService(_dbPath).SnapshotSafetyBackup();

            using var conn = GameLoopKeymapImportService.OpenReadWrite(_dbPath);

            var modeRaw = GameLoopKeymapImportService.ReadRow(conn, GameLoopKeymapTransform.ModeKey);
            var lastModeRaw = GameLoopKeymapImportService.ReadRow(conn, GameLoopKeymapTransform.LastModeKey);
            var localRaw = GameLoopConfigsDbService.ReadConfigValue(conn, GameLoopConfigsDbService.PubgLocalConfigKey);

            if (!File.Exists(BackupPath))
                SaveOriginalBackup(modeRaw, lastModeRaw, localRaw);

            JsonObject? localObj = null;
            if (aspectRequested && !string.IsNullOrWhiteSpace(localRaw))
            {
                try { localObj = JsonNode.Parse(localRaw)?.AsObject(); }
                catch { localObj = null; }
                if (localObj != null)
                {
                    localObj["aspect_ratio"] = aspectInt;
                    localObj["user_select_aspect_ratio"] = userSelectAspect;
                }
            }
            var aspectWillWrite = aspectRequested && localObj != null;

            var mode = string.IsNullOrWhiteSpace(modeRaw)
                ? new JsonObject { ["modeId"] = GameLoopKeymapImportService.KeymapModeId, ["solutions"] = new JsonObject() }
                : JsonNode.Parse(modeRaw)?.AsObject() ?? new JsonObject();
            if (mode["solutions"] is not JsonObject solutions)
            {
                solutions = new JsonObject();
                mode["solutions"] = solutions;
            }
            solutions[solutionId] = new JsonObject
            {
                ["inputType"] = 1,
                ["level"] = 0,
                ["solutionId"] = solutionId,
                ["solutionName"] = solutionName,
                ["sourceDesc"] = new JsonObject { ["solutionId"] = solutionId, ["sourceType"] = 0 }
            };
            mode["lastSolutionId"] = solutionId;
            mode["lastSolutionIdType"] = new JsonObject { ["id"] = solutionId, ["type"] = 0 };
            mode["modeId"] = GameLoopKeymapImportService.KeymapModeId;

            var dataKey = GameLoopKeymapTransform.KeymapDataKeyPrefix + solutionId;

            using (var tx = conn.BeginTransaction())
            {
                GameLoopKeymapImportService.UpsertKeyMapRow(conn, dataKey, transformed, "0", tx);
                GameLoopKeymapImportService.WriteRow(conn, GameLoopKeymapTransform.ModeKey, mode.ToJsonString(), tx);
                GameLoopKeymapImportService.UpsertKeyMapRow(conn,
                    GameLoopKeymapTransform.LastModeKey, GameLoopKeymapImportService.KeymapModeId.ToString(), "", tx);

                if (template.Screenshot.Length > 0)
                    UpsertScreenshot(conn, tx, solutionId, template.Screenshot);

                using (var aux = conn.CreateCommand())
                {
                    aux.Transaction = tx;
                    aux.CommandText =
                        "INSERT INTO key_map_aux_setting (pkg_name, tips, remark) VALUES ($pkg, 1, 0) " +
                        "ON CONFLICT(pkg_name) DO UPDATE SET tips = 1;";
                    aux.Parameters.AddWithValue("$pkg", GameLoopKeymapImportService.UserPkg);
                    aux.ExecuteNonQuery();
                }

                if (aspectWillWrite && localObj != null)
                    GameLoopConfigsDbService.WriteConfigValue(conn, GameLoopConfigsDbService.PubgLocalConfigKey, localObj.ToJsonString(), tx);

                tx.Commit();
            }

            var stored = GameLoopKeymapImportService.ReadRow(conn, dataKey);
            var modeAfter = GameLoopKeymapImportService.ReadRow(conn, GameLoopKeymapTransform.ModeKey);
            var lastAfter = GameLoopKeymapImportService.ReadRow(conn, GameLoopKeymapTransform.LastModeKey);
            var keymapVerified = GameLoopKeymapTransform.IsStoredEquivalent(stored, transformed) &&
                                 VerifyModePointsTo(modeAfter, solutionId) &&
                                 lastAfter == GameLoopKeymapImportService.KeymapModeId.ToString();

            var aspectApplied = false;
            if (aspectWillWrite)
            {
                var localAfter = GameLoopConfigsDbService.ReadConfigValue(conn, GameLoopConfigsDbService.PubgLocalConfigKey);
                aspectApplied = VerifyAspect(localAfter, aspectInt, userSelectAspect);
            }

            if (!keymapVerified)
            {
                return new KeymapProfileApplyResult(false, false, aspectApplied, solutionId, solutionName,
                    "Keymap was written but could not be verified in Configs.db.", pinCount);
            }

            SaveAppliedRecord(profile, solutionId, solutionName, aspectApplied);

            var message = !aspectRequested
                ? $"Profile {profile.Name} applied ({pinCount} bindings). Aspect {profile.AspectLabel} has no GameLoop preset, so emulator aspect was left unchanged."
                : aspectApplied
                    ? $"Profile {profile.Name} applied ({pinCount} bindings), aspect {profile.AspectLabel} verified."
                    : $"Profile {profile.Name} applied ({pinCount} bindings), but the emulator aspect could not be verified.";

            return new KeymapProfileApplyResult(true, true, aspectApplied, solutionId, solutionName, message, pinCount);
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Log("KeymapProfile", ex.Message);
            return new KeymapProfileApplyResult(false, false, false, solutionId, solutionName,
                $"Profile apply failed (close GameLoop first if it is running): {ex.Message}", pinCount);
        }
    }

    public KeymapProfileRestoreResult RestoreOriginal()
    {
        if (!File.Exists(BackupPath))
            return new KeymapProfileRestoreResult(false, "No original keymap backup found.");
        if (!File.Exists(_dbPath))
            return new KeymapProfileRestoreResult(false, "GameLoop Configs.db not found.");

        var schema = new GameLoopConfigsDbService(_dbPath).PreflightSchemaCheck(requireKeymapTables: true);
        if (!schema.Ok)
        {
            DiagnosticLogger.Log("KeymapProfile", "Restore schema gate blocked: " + schema.Error);
            return new KeymapProfileRestoreResult(false, schema.Error);
        }

        try
        {
            var backup = JsonNode.Parse(File.ReadAllText(BackupPath))?.AsObject();
            if (backup == null)
                return new KeymapProfileRestoreResult(false, "Original keymap backup is unreadable.");

            var modeExisted = backup["modeExisted"]?.GetValue<bool>() == true;
            var modeRaw = backup["modeRaw"]?.GetValue<string>();
            var lastExisted = backup["lastModeExisted"]?.GetValue<bool>() == true;
            var lastRaw = backup["lastModeRaw"]?.GetValue<string>();
            var localExisted = backup["localConfigExisted"]?.GetValue<bool>() == true;
            var aspectNode = backup["aspectRatio"]?.DeepClone();
            var userSelectNode = backup["userSelectAspectRatio"]?.DeepClone();

            using var conn = GameLoopKeymapImportService.OpenReadWrite(_dbPath);
            var localRaw = GameLoopConfigsDbService.ReadConfigValue(conn, GameLoopConfigsDbService.PubgLocalConfigKey);

            using (var tx = conn.BeginTransaction())
            {
                if (modeExisted)
                    GameLoopKeymapImportService.WriteRow(conn, GameLoopKeymapTransform.ModeKey, modeRaw ?? "", tx);
                else
                    DeleteRow(conn, GameLoopKeymapTransform.ModeKey, tx);

                if (lastExisted)
                    GameLoopKeymapImportService.WriteRow(conn, GameLoopKeymapTransform.LastModeKey, lastRaw ?? "", tx);
                else
                    DeleteRow(conn, GameLoopKeymapTransform.LastModeKey, tx);

                if (localExisted && !string.IsNullOrWhiteSpace(localRaw))
                {
                    JsonObject? localObj = null;
                    try { localObj = JsonNode.Parse(localRaw)?.AsObject(); }
                    catch { localObj = null; }
                    if (localObj != null)
                    {
                        if (aspectNode != null) localObj["aspect_ratio"] = aspectNode.DeepClone();
                        else localObj.Remove("aspect_ratio");
                        if (userSelectNode != null) localObj["user_select_aspect_ratio"] = userSelectNode.DeepClone();
                        else localObj.Remove("user_select_aspect_ratio");
                        GameLoopConfigsDbService.WriteConfigValue(conn, GameLoopConfigsDbService.PubgLocalConfigKey, localObj.ToJsonString(), tx);
                    }
                }

                tx.Commit();
            }

            var modeAfter = GameLoopKeymapImportService.ReadRow(conn, GameLoopKeymapTransform.ModeKey);
            var lastAfter = GameLoopKeymapImportService.ReadRow(conn, GameLoopKeymapTransform.LastModeKey);
            var verified = modeExisted ? modeAfter == (modeRaw ?? "") : modeAfter == null;
            verified &= lastExisted ? lastAfter == (lastRaw ?? "") : lastAfter == null;

            if (localExisted && aspectNode != null)
            {
                var localAfter = GameLoopConfigsDbService.ReadConfigValue(conn, GameLoopConfigsDbService.PubgLocalConfigKey);
                verified &= VerifyAspectValue(localAfter);
            }

            if (!verified)
                return new KeymapProfileRestoreResult(false, "Original keymap could not be verified after restore.");

            TryDelete(AppliedPath);
            return new KeymapProfileRestoreResult(true, "Original keymap and aspect restored.");

            bool VerifyAspectValue(string? raw)
            {
                try
                {
                    var obj = string.IsNullOrWhiteSpace(raw) ? null : JsonNode.Parse(raw)?.AsObject();
                    if (obj == null) return false;
                    return JsonNode.DeepEquals(obj["aspect_ratio"], aspectNode) &&
                           JsonNode.DeepEquals(obj["user_select_aspect_ratio"], userSelectNode);
                }
                catch
                {
                    return false;
                }
            }
        }
        catch (Exception ex)
        {
            return new KeymapProfileRestoreResult(false, $"Restore failed: {ex.Message}");
        }
    }

    private void SaveOriginalBackup(string? modeRaw, string? lastModeRaw, string? localRaw)
    {
        JsonObject? localObj = null;
        if (!string.IsNullOrWhiteSpace(localRaw))
        {
            try { localObj = JsonNode.Parse(localRaw)?.AsObject(); }
            catch { localObj = null; }
        }

        var backup = new JsonObject
        {
            ["modeExisted"] = modeRaw != null,
            ["modeRaw"] = modeRaw is null ? null : JsonValue.Create(modeRaw),
            ["lastModeExisted"] = lastModeRaw != null,
            ["lastModeRaw"] = lastModeRaw is null ? null : JsonValue.Create(lastModeRaw),
            ["localConfigExisted"] = localRaw != null,
            ["aspectRatio"] = localObj?["aspect_ratio"]?.DeepClone(),
            ["userSelectAspectRatio"] = localObj?["user_select_aspect_ratio"]?.DeepClone()
        };
        Directory.CreateDirectory(_dataDir);
        File.WriteAllText(BackupPath, backup.ToJsonString());
    }

    private void SaveAppliedRecord(PerspectiveAspectProfile profile, string solutionId, string solutionName, bool aspectApplied)
    {
        var record = new JsonObject
        {
            ["profileId"] = PerspectiveProfileCatalog.StorageKey(profile),
            ["width"] = profile.Width,
            ["height"] = profile.Height,
            ["solutionId"] = solutionId,
            ["solutionName"] = solutionName,
            ["aspectApplied"] = aspectApplied,
            ["appliedAtUtc"] = DateTimeOffset.UtcNow.ToString("O")
        };
        Directory.CreateDirectory(_dataDir);
        File.WriteAllText(AppliedPath, record.ToJsonString());
    }

    private static bool VerifyModePointsTo(string? modeRaw, string solutionId)
    {
        if (string.IsNullOrWhiteSpace(modeRaw)) return false;
        try
        {
            var mode = JsonNode.Parse(modeRaw)?.AsObject();
            if (mode == null) return false;
            if (mode["lastSolutionId"]?.GetValue<string>() != solutionId) return false;
            if (mode["lastSolutionIdType"]?["id"]?.GetValue<string>() != solutionId) return false;
            return mode["solutions"] is JsonObject solutions && solutions[solutionId] is JsonObject;
        }
        catch
        {
            return false;
        }
    }

    private static bool VerifyAspect(string? raw, int aspect, bool userSelect)
    {
        if (string.IsNullOrWhiteSpace(raw)) return false;
        try
        {
            var root = JsonNode.Parse(raw)?.AsObject();
            if (root == null) return false;
            var a = root["aspect_ratio"];
            var u = root["user_select_aspect_ratio"];
            return a is JsonValue av && av.TryGetValue<int>(out var ai) && ai == aspect &&
                   u is JsonValue uv && uv.TryGetValue<bool>(out var ub) && ub == userSelect;
        }
        catch
        {
            return false;
        }
    }

    private static void UpsertScreenshot(SqliteConnection conn, SqliteTransaction tx, string solutionId, byte[] pic)
    {
        using (var upd = conn.CreateCommand())
        {
            upd.Transaction = tx;
            upd.CommandText = "UPDATE key_map_screenshot SET pic = $pic WHERE pkg_name = $pkg AND mode_id = $mode AND solution_id = $sol;";
            upd.Parameters.AddWithValue("$pic", pic);
            upd.Parameters.AddWithValue("$pkg", GameLoopKeymapImportService.UserPkg);
            upd.Parameters.AddWithValue("$mode", GameLoopKeymapImportService.KeymapModeId.ToString());
            upd.Parameters.AddWithValue("$sol", solutionId);
            if (upd.ExecuteNonQuery() > 0) return;
        }

        using var ins = conn.CreateCommand();
        ins.Transaction = tx;
        ins.CommandText = "INSERT INTO key_map_screenshot (pkg_name, mode_id, solution_id, pic) VALUES ($pkg, $mode, $sol, $pic);";
        ins.Parameters.AddWithValue("$pkg", GameLoopKeymapImportService.UserPkg);
        ins.Parameters.AddWithValue("$mode", GameLoopKeymapImportService.KeymapModeId.ToString());
        ins.Parameters.AddWithValue("$sol", solutionId);
        ins.Parameters.AddWithValue("$pic", pic);
        ins.ExecuteNonQuery();
    }

    private static void DeleteRow(SqliteConnection conn, string key, SqliteTransaction tx)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "DELETE FROM key_map_configs_cache_official WHERE key = $key;";
        cmd.Parameters.AddWithValue("$key", key);
        cmd.ExecuteNonQuery();
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch { }
    }
}
