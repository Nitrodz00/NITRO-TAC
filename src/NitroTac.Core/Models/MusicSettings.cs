namespace NitroTac.Core.Models;

public static class MusicSettings
{
    public const double DefaultVolume = 0.45;
    public const double VolumeStep = 0.10;

    public static double ClampVolume(double volume) =>
        double.IsNaN(volume) || double.IsInfinity(volume) ? DefaultVolume : Math.Clamp(volume, 0.0, 1.0);

    public static double StepVolume(double current, int direction) =>
        Math.Round(ClampVolume(ClampVolume(current) + Math.Sign(direction) * VolumeStep), 2);

    public static int Percent(double volume) => (int)Math.Round(ClampVolume(volume) * 100);
}
