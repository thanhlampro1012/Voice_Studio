using NAudio.CoreAudioApi;
using NAudio.Wave;
using VoiceStudio.Core.Diagnostics;
using VoiceStudio.Core.Interfaces;

namespace VoiceStudio.Audio;

/// <summary>
/// Safe local WAV playback preview player for saved recordings (F-V06, V10).
/// Uses selected Monitor render endpoint (or default render if unspecified), NEVER opens microphone,
/// and respects MasterMute.
/// </summary>
public sealed class RecordingPreviewPlayer : IDisposable
{
    private readonly object _sync = new();
    private readonly IAppLogger? _logger;
    private MMDevice? _device;
    private WaveFileReader? _reader;
    private WasapiPlayer? _player;
    private bool _muted;
    private float _volume = 0.8f;
    private bool _disposed;

    public RecordingPreviewPlayer(IAppLogger? logger = null)
    {
        _logger = logger;
    }

    public event EventHandler? PlaybackEnded;

    public bool IsPlaying
    {
        get
        {
            lock (_sync)
            {
                return _player?.PlaybackState == PlaybackState.Playing;
            }
        }
    }

    public string? ActiveFilePath { get; private set; }

    /// <summary>Đã phát được bao nhiêu phần của tệp, từ 0 tới 1.</summary>
    public double Progress
    {
        get
        {
            lock (_sync)
            {
                return _reader is { Length: > 0 } reader ? Math.Clamp(reader.Position / (double)reader.Length, 0.0, 1.0) : 0.0;
            }
        }
    }

    public bool TryPlay(string wavFilePath, string? monitorEndpointId, bool masterMute, double volume = 0.8)
    {
        Stop();

        if (string.IsNullOrWhiteSpace(wavFilePath) || !File.Exists(wavFilePath))
        {
            return false;
        }

        lock (_sync)
        {
            if (_disposed)
            {
                return false;
            }

            try
            {
                using var enumerator = new MMDeviceEnumerator();
                if (!string.IsNullOrWhiteSpace(monitorEndpointId))
                {
                    _device = enumerator.GetDevice(monitorEndpointId);
                }
                else if (enumerator.TryGetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia, out var def))
                {
                    _device = def;
                }

                if (_device is null)
                {
                    return false;
                }

                _reader = new WaveFileReader(wavFilePath);
                _player = new WasapiPlayerBuilder()
                    .WithDevice(_device)
                    .WithSharedMode()
                    .WithEventSync()
                    .WithLatency(25)
                    .Build();

                _muted = masterMute;
                _volume = (float)Math.Clamp(volume, 0.0, 1.0);
                _player.Volume = _muted ? 0f : _volume;
                _player.Init(_reader);
                _player.PlaybackStopped += OnPlayerStopped;
                ActiveFilePath = wavFilePath;
                _player.Play();
                return true;
            }
            catch (Exception ex)
            {
                _logger?.Warn($"Failed to play recording preview '{Path.GetFileName(wavFilePath)}': {ex.Message}");
                StopCoreNoLock();
                return false;
            }
        }
    }

    public void SetMuted(bool muted)
    {
        lock (_sync)
        {
            _muted = muted;
            if (_player is not null)
            {
                _player.Volume = _muted ? 0f : _volume;
            }
        }
    }

    public void Stop()
    {
        lock (_sync)
        {
            StopCoreNoLock();
        }
    }

    private void OnPlayerStopped(object? sender, StoppedEventArgs e)
    {
        lock (_sync)
        {
            StopCoreNoLock();
        }
        PlaybackEnded?.Invoke(this, EventArgs.Empty);
    }

    private void StopCoreNoLock()
    {
        if (_player is not null)
        {
            _player.PlaybackStopped -= OnPlayerStopped;
            SafeGuard.TryHardwareStop(_player.Stop, _logger, "PreviewPlayer.Stop");
            SafeGuard.TryDispose(_player, _logger, "PreviewPlayer.Dispose");
            _player = null;
        }

        _reader?.Dispose();
        _reader = null;
        _device?.Dispose();
        _device = null;
        ActiveFilePath = null;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Stop();
    }
}
