using System.IO;
using System.Windows.Media;
using NitroTac.Core.Models;

namespace NitroTac.App.Services;

public sealed class MusicPlayerService : IDisposable
{
    public const string RelativeTrackPath = @"Assets\Audio\pubg-theme.mp3";

    private readonly MediaPlayer _player = new();
    private readonly string _trackPath;
    private bool _enabled;
    private double _volume;
    private bool _started;
    private bool _disposed;

    public string TrackPath => _trackPath;
    public bool TrackAvailable { get; }
    public bool IsEnabled => _enabled;
    public bool IsPlaying { get; private set; }
    public double Volume => _volume;

    public event Action? StateChanged;

    public MusicPlayerService(bool enabled, double volume, string? baseDirectory = null)
    {
        _trackPath = Path.Combine(baseDirectory ?? AppContext.BaseDirectory, RelativeTrackPath);
        TrackAvailable = File.Exists(_trackPath);
        _volume = MusicSettings.ClampVolume(volume);
        _enabled = enabled;
        _player.Volume = _volume;
        _player.MediaEnded += (_, _) =>
        {
            if (!_enabled || _disposed || !TrackAvailable) return;
            try
            {
                _player.Position = TimeSpan.Zero;
                _player.Play();
                IsPlaying = true;
            }
            catch
            {
                IsPlaying = false;
            }
            StateChanged?.Invoke();
        };
        _player.MediaFailed += (_, _) =>
        {
            IsPlaying = false;
            _started = false;
            StateChanged?.Invoke();
        };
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
        _player.Volume = _volume;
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
            if (!_started)
            {
                _player.Open(new Uri(_trackPath, UriKind.Absolute));
                _player.Volume = _volume;
                _started = true;
            }
            _player.Play();
            IsPlaying = true;
        }
        catch
        {
            IsPlaying = false;
        }
    }

    private void StopCore()
    {
        try { _player.Stop(); } catch { }
        IsPlaying = false;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _enabled = false;
        try
        {
            _player.Stop();
            _player.Close();
        }
        catch { }
        IsPlaying = false;
    }
}
