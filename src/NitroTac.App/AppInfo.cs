using NitroTac.Core.Services;

namespace NitroTac.App;

public static class AppInfo
{
    public static Version Version { get; } =
        UpdateService.NormalizeVersion(typeof(App).Assembly.GetName().Version ?? new Version(0, 0, 0, 0));

    public static string DisplayVersion => UpdateService.FormatVersion(Version);
}
