namespace NitroTac.Core.Models;

public sealed class KeyBindingPin
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string KeyLabel { get; set; } = "F";
    public string ActionName { get; set; } = "Action";
    public double XPercent { get; set; } = 50.0; // 0..100
    public double YPercent { get; set; } = 50.0; // 0..100
    /// <summary>Relative button size (%): lets each screen profile keep a balanced key size.</summary>
    public double SizePercent { get; set; } = 100.0;
}

public sealed class KeymapLayout
{
    public string Id { get; set; } = "1080p-default";
    public string Name { get; set; } = "1080p Standard HUD";
    /// <summary>tps | fps | ads | vehicle — selects the built-in perspective preset this layout belongs to.</summary>
    public string Perspective { get; set; } = "tps";
    /// <summary>Screen/aspect profile id this layout belongs to (e.g. 1920x1080, 1720x1440, custom-1600x900).</summary>
    public string ProfileId { get; set; } = "1920x1080";
    public int ResolutionWidth { get; set; } = 1920;
    public int ResolutionHeight { get; set; } = 1080;
    public string? ReferenceImagePath { get; set; }
    public List<KeyBindingPin> Bindings { get; set; } = [];
    /// <summary>
    /// Coordinate mapping version the ready layout was generated with. 0 (missing) means the
    /// legacy horizontal-only squeeze; layouts are rebased on load when it differs from the current mapping.
    /// </summary>
    public int MappingVersion { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
