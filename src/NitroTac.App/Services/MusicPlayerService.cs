using System.IO;
using System.Runtime.InteropServices;
using NitroTac.Core.Models;

namespace NitroTac.App.Services;

public sealed class MusicPlayerService : IDisposable
{
    public const string RelativeTrackPath = @"Assets\Audio\pubg-theme.mp3";

    private const int MciVolumeMax = 1000;
    private readonly string _trackPath;
    private readonly string _alias = "nitrotac_music_" + Guid.NewGuid().ToString("N")[..10];
    private bool _enabled;
    private bool _opened;
    private double _volume;
    private bool _disposed;

    public string TrackPath => _trackPath;
    public bool TrackAvailable { get; }
    public bool IsEnabled => _enabled;
    public bool IsPlaying { get; private set; }
    public double Volume => _volume;

    public event Action? StateChanged;

    [DllImport("winmm.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int mciSendString(string command, System.Text.StringBuilder? returnValue, int returnLength, IntPtr hwnd);

    public MusicPlayerService(bool enabled, double volume, string? baseDirectory = null)
    {
        _trackPath = Path.Combine(baseDirectory ?? AppContext.BaseDirectory, RelativeTrackPath);
        TrackAvailable = File.Exists(_trackPath);
        _volume = MusicSettings.ClampVolume(volume);
        _enabled = enabled;
    }

    public void StartIfEnabled()
    {
        if (_enabled) PlayCore();
    }

    public void SetEnabled(bool enabled)
    {
        if (_disposed) return;
        _enabled = enabled;
        if (enabled) PlayCore();
        else StopCore();
        StateChanged?.Invoke();
    }

    public void Toggle() => SetEnabled(!_enabled);

    public void SetVolume(double volume)
    {
        _volume = MusicSettings.ClampVolume(volume);
        if (_disposed) return;
        ApplyVolume();
        StateChanged?.Invoke();
    }

    public void StepVolume(int direction) => SetVolume(MusicSettings.StepVolume(_volume, direction));

    private void PlayCore()
    {
        if (_disposed || !TrackAvailable)
        {
            IsPlaying = false;
            return;
        }
        try
        {
            if (!_opened)
            {
                // Windows MCI MPEGVideo playback works even when Windows Media Player is not installed.
                if (MciSend($"open \"{_trackPath}\" type mpegvideo alias {_alias}") != 0)
                {
                    IsPlaying = false;
                    return;
                }
                _opened = true;
            }
            ApplyVolume();
            IsPlaying = MciSend($"play {_alias} from 0 repeat") == 0;
        }
        catch
        {
            IsPlaying = false;
        }
    }

    private void StopCore()
    {
        if (_opened)
            MciSend($"stop {_alias}");
        IsPlaying = false;
    }

    private void ApplyVolume()
    {
        if (!_opened) return;
        var level = (int)Math.Round(Math.Clamp(_volume, 0, 1) * MciVolumeMax);
        MciSend($"setaudio {_alias} volume to {level}");
    }

    private static int MciSend(string command)
    {
        try
        {
            return mciSendString(command, null, 0, IntPtr.Zero);
        }
        catch
        {
            return -1;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _enabled = false;
        if (_opened)
        {
            MciSend($"stop {_alias}");
            MciSend($"close {_alias}");
            _opened = false;
        }
        IsPlaying = false;
    }
}
