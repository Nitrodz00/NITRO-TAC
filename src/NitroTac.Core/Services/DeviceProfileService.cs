using Microsoft.Win32;
using NitroTac.Core.Models;

namespace NitroTac.Core.Services;

public sealed class DeviceValidationResult
{
    public bool IsValid { get; init; } = true;
    public List<string> Warnings { get; init; } = [];
}

public sealed class DeviceProfileService
{
    private const string ProfileFile = "device_profile.json";
    private const string CustomFile = "custom_devices.json";
    private readonly JsonStore _store;

    public DeviceProfileService(JsonStore store) => _store = store;

    public DeviceProfile LoadProfile() =>
        _store.Load(ProfileFile, () => PresetCatalog.DevicePresets[0].Clone());

    public IReadOnlyList<DeviceProfile> LoadCustomDevices() =>
        _store.Load(CustomFile, () => new List<DeviceProfile>());

    public DeviceValidationResult SaveCustomDevice(DeviceProfile profile)
    {
        var result = new DeviceValidationResult();
        if (string.IsNullOrWhiteSpace(profile.Manufacturer) || string.IsNullOrWhiteSpace(profile.Model) ||
            string.IsNullOrWhiteSpace(profile.Board))
        {
            result.Warnings.Add("Manufacturer, Model and Board are required for a custom device.");
            return new DeviceValidationResult { IsValid = false, Warnings = result.Warnings };
        }

        profile.Manufacturer = profile.Manufacturer.Trim();
        profile.Model = profile.Model.Trim();
        profile.Board = profile.Board.Trim();
        profile.Name = string.IsNullOrWhiteSpace(profile.Name) ? $"{profile.Manufacturer} {profile.Model}" : profile.Name.Trim();
        profile.Category = DeviceCategory.Custom;
        profile.IsPreset = false;
        profile.Id = $"custom-{profile.Manufacturer}-{profile.Model}".ToLowerInvariant()
            .Replace(' ', '-').Replace('/', '-').Replace('\\', '-');
        profile.CpuCores = Math.Clamp(profile.CpuCores, 1, Math.Max(1, Environment.ProcessorCount));
        profile.RamMb = Math.Clamp(profile.RamMb, 1024, 32768);

        var list = LoadCustomDevices().ToList();
        list.RemoveAll(c => string.Equals(c.Id, profile.Id, StringComparison.OrdinalIgnoreCase));
        list.Add(profile.Clone());
        _store.Save(CustomFile, list);
        return result;
    }

    public bool DeleteCustomDevice(string id)
    {
        var list = LoadCustomDevices().ToList();
        if (list.RemoveAll(c => string.Equals(c.Id, id, StringComparison.OrdinalIgnoreCase)) == 0)
            return false;
        _store.Save(CustomFile, list);
        return true;
    }

    public DeviceValidationResult ValidateAgainstHost(DeviceProfile profile, int hostLogicalCores, double hostRamGb)
    {
        var result = new DeviceValidationResult();
        if (string.IsNullOrWhiteSpace(profile.Model) || string.IsNullOrWhiteSpace(profile.Manufacturer))
        {
            result.Warnings.Add("Manufacturer and Model should not be empty.");
        }
        if (profile.CpuCores > Math.Max(1, hostLogicalCores - 2))
        {
            result.Warnings.Add($"Assigning {profile.CpuCores} cores leaves fewer than 2 cores for Windows ({hostLogicalCores} total).");
        }
        var maxRecommendedRamMb = Math.Max(2048, (int)((hostRamGb - 4.0) * 1024));
        if (profile.RamMb > maxRecommendedRamMb)
        {
            result.Warnings.Add($"Assigning {profile.RamMb} MB RAM leaves less than 4 GB headroom for Windows ({hostRamGb:F1} GB total).");
        }
        return result;
    }

    public string Apply(DeviceProfile profile, GameLoopInstallInfo install)
    {
        profile.CpuCores = Math.Clamp(profile.CpuCores, 1, Math.Max(1, Environment.ProcessorCount));
        profile.RamMb = Math.Clamp(profile.RamMb, 1024, 32768);
        _store.Save(ProfileFile, profile);

        if (install.Detected || GameLoopDetector.HasUserRegistryKey())
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(GameLoopDetector.RegistrySubKey))
                {
                    key.SetValue("VMCpuCount", profile.CpuCores, RegistryValueKind.DWord);
                    key.SetValue("VMMemorySizeInMB", profile.RamMb, RegistryValueKind.DWord);
                    key.SetValue("DeviceManufacturer", profile.Manufacturer.Trim(), RegistryValueKind.String);
                    key.SetValue("DeviceModel", profile.Model.Trim(), RegistryValueKind.String);
                    key.SetValue("DeviceBoard", profile.Board.Trim(), RegistryValueKind.String);
                }

                using (var common = Registry.CurrentUser.CreateSubKey(GameLoopDetector.GameLoop7CommonSubKey))
                {
                    common.SetValue("PerformanceCpuCoreNum", profile.CpuCores, RegistryValueKind.DWord);
                    common.SetValue("PerformanceMemoryGb", Math.Max(1, (int)Math.Round(profile.RamMb / 1024.0)), RegistryValueKind.DWord);
                }

                using var verifyKey = Registry.CurrentUser.OpenSubKey(GameLoopDetector.RegistrySubKey);
                var verified = verifyKey != null &&
                    Convert.ToInt32(verifyKey.GetValue("VMCpuCount") ?? -1) == profile.CpuCores &&
                    Convert.ToInt32(verifyKey.GetValue("VMMemorySizeInMB") ?? -1) == profile.RamMb &&
                    string.Equals(verifyKey.GetValue("DeviceManufacturer") as string, profile.Manufacturer.Trim(), StringComparison.Ordinal) &&
                    string.Equals(verifyKey.GetValue("DeviceModel") as string, profile.Model.Trim(), StringComparison.Ordinal) &&
                    string.Equals(verifyKey.GetValue("DeviceBoard") as string, profile.Board.Trim(), StringComparison.Ordinal);
                if (!verified)
                    return "Saved locally, but registry read-back failed — a security tool may have blocked the write.";

                var dbSvc = new GameLoopConfigsDbService();
                string? dbNote = null;
                var dbOk = true;
                if (dbSvc.Exists)
                    dbOk = dbSvc.ApplyDeviceProfile(profile, out dbNote);

                return dbOk
                    ? $"Saved and verified device profile: registry read-back OK{(dbNote != null ? $"; {dbNote}" : "")}"
                    : $"Saved; registry verified but Configs.db sync failed: {dbNote}";
            }
            catch (Exception ex)
            {
                return $"Saved locally. Registry skipped: {ex.Message}";
            }
        }

        return "Saved locally (GameLoop not detected — ready to apply once installed).";
    }
}
