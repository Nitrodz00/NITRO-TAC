namespace NitroTac.Core.Models;

public enum DeviceCategory
{
    Phone = 0,
    Tablet = 1,
    Custom = 2
}

public sealed class DeviceProfile
{
    public string Id { get; set; } = "rog-phone-6";
    public string Name { get; set; } = "";
    public DeviceCategory Category { get; set; } = DeviceCategory.Phone;
    public string Manufacturer { get; set; } = "ASUS";
    public string Model { get; set; } = "ASUS_AI2201_D";
    public string Board { get; set; } = "taro";
    public string Chipset { get; set; } = "";
    public int PhysicalCpuCores { get; set; }
    public int PhysicalRamMb { get; set; }
    public string SpecNote { get; set; } = "";
    public int CpuCores { get; set; } = 4;
    public int RamMb { get; set; } = 4096;
    public bool IsPreset { get; set; } = true;

    public DeviceProfile Clone() => new()
    {
        Id = Id,
        Name = Name,
        Category = Category,
        Manufacturer = Manufacturer,
        Model = Model,
        Board = Board,
        Chipset = Chipset,
        PhysicalCpuCores = PhysicalCpuCores,
        PhysicalRamMb = PhysicalRamMb,
        SpecNote = SpecNote,
        CpuCores = CpuCores,
        RamMb = RamMb,
        IsPreset = IsPreset
    };
}
