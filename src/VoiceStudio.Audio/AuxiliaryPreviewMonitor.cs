using NAudio.CoreAudioApi;
using NAudio.Wave;
using VoiceStudio.Core.Audio;
using VoiceStudio.Core.Contracts;
using VoiceStudio.Core.Diagnostics;
using VoiceStudio.Core.Interfaces;
using VoiceStudio.Core.Routing;

namespace VoiceStudio.Audio;

/// <summary>
/// Local-only monitor output for auditioning Soundboard effects and Karaoke backing tracks while Live Mic is OFF.
/// - NEVER activates any microphone capture device (preserves cold-OFF privacy invariant).
/// - NEVER routes into Virtual Cable endpoints (prevents accidental leak into Discord/Meet).
/// - Automatically yields & stops immediately when WasapiAudioSession enters Live mode.
/// </summary>
public sealed class AuxiliaryPreviewMonitor : IDisposable
{
    private readonly IAudioDeviceService _deviceService;
    private readonly IAuxiliaryAudioSource _karaokeSource;
    private readonly IAuxiliaryAudioSource _soundboardSource;
    private readonly IAppLogger? _logger;
    private readonly object _sync = new();

    private MMDevice? _renderDevice;
    private WasapiPlayer? _player;
    private AuxMixWaveProvider? _provider;
    private string? _boundEndpointId;
    private bool _disposed;

    public AuxiliaryPreviewMonitor(
        IAudioDeviceService deviceService,
        IAuxiliaryAudioSource karaokeSource,
        IAuxiliaryAudioSource soundboardSource,
        IAppLogger? logger = null)
    {
        _deviceService = deviceService ?? throw new ArgumentNullException(nameof(deviceService));
        _karaokeSource = karaokeSource ?? throw new ArgumentNullException(nameof(karaokeSource));
        _soundboardSource = soundboardSource ?? throw new ArgumentNullException(nameof(soundboardSource));
        _logger = logger;
    }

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

    public bool EnsureStarted(AppSettings settings)
    {
        lock (_sync)
        {
            if (_disposed)
            {
                return false;
            }

            var targetEndpointId = ResolveSafeLocalRenderEndpoint(settings.MonitorEndpointId);
            if (string.IsNullOrWhiteSpace(targetEndpointId))
            {
                return false;
            }

            if (_player is { PlaybackState: PlaybackState.Playing } &&
                string.Equals(_boundEndpointId, targetEndpointId, StringComparison.Ordinal))
            {
                _provider?.UpdateVolumes(settings.Routing, settings.MasterMute);
                return true;
            }

            StopNoLock();

            try
            {
                using var enumerator = new MMDeviceEnumerator();
                _renderDevice = enumerator.GetDevice(targetEndpointId);
                _player = new WasapiPlayerBuilder()
                    .WithDevice(_renderDevice)
                    .WithSharedMode()
                    .WithEventSync()
                    .WithLatency(20)
                    .Build();

                var mixFmt = _player.DeviceMixFormat ?? WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);
                _provider = new AuxMixWaveProvider(mixFmt, _karaokeSource, _soundboardSource, settings.Routing, settings.MasterMute);
                _player.Init(_provider);
                _boundEndpointId = targetEndpointId;
                _player.Play();
                return true;
            }
            catch (Exception ex)
            {
                _logger?.Warn($"Could not start local auxiliary preview monitor: {ex.Message}");
                StopNoLock();
                return false;
            }
        }
    }

    public void UpdateRouting(AppSettings settings)
    {
        lock (_sync)
        {
            _provider?.UpdateVolumes(settings.Routing, settings.MasterMute);
        }
    }

    public void StopIfIdle()
    {
        if (!_karaokeSource.IsActive && !_soundboardSource.IsActive)
        {
            Stop();
        }
    }

    public void Stop()
    {
        lock (_sync)
        {
            StopNoLock();
        }
    }

    private string? ResolveSafeLocalRenderEndpoint(string? preferredMonitorId)
    {
        var renders = _deviceService.EnumerateDevices(AudioDeviceFlow.Render);
        if (!string.IsNullOrWhiteSpace(preferredMonitorId))
        {
            var chosen = renders.FirstOrDefault(r =>
                r.IsAvailable &&
                string.Equals(r.EndpointId, preferredMonitorId, StringComparison.Ordinal) &&
                !r.IsLikelyVirtualCable &&
                !RoutingValidator.IsLikelyVirtualCableName(r.FriendlyName));
            if (chosen is not null)
            {
                return chosen.EndpointId;
            }
        }

        var fallback = renders.FirstOrDefault(r =>
            r.IsAvailable && r.IsDefault && !r.IsLikelyVirtualCable && !RoutingValidator.IsLikelyVirtualCableName(r.FriendlyName))
            ?? renders.FirstOrDefault(r =>
                r.IsAvailable && !r.IsLikelyVirtualCable && !RoutingValidator.IsLikelyVirtualCableName(r.FriendlyName));

        return fallback?.EndpointId;
    }

    private void StopNoLock()
    {
        if (_player is not null)
        {
            SafeGuard.TryHardwareStop(_player.Stop, _logger, "AuxPreview.Stop");
            SafeGuard.TryDispose(_player, _logger, "AuxPreview.Dispose");
            _player = null;
        }

        SafeGuard.TryDispose(_renderDevice, _logger, "AuxPreview.Device");
        _renderDevice = null;
        _provider = null;
        _boundEndpointId = null;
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

    private sealed class AuxMixWaveProvider : IWaveProvider
    {
        private const float Ceiling = 0.891250938f;

        private readonly AudioFormatInfo _deviceFormat;
        private readonly IAuxiliaryAudioSource _karaoke;
        private readonly IAuxiliaryAudioSource _board;
        private readonly AdaptiveResampler _resampler = new();
        private readonly float[] _kScratch = new float[4096];
        private readonly float[] _sScratch = new float[4096];
        private readonly float[] _mix48k = new float[4096];
        private readonly float[] _deviceMonoScratch = new float[8192];

        private volatile float _backingVol;
        private volatile float _boardVol;
        private volatile float _monitorVol;
        private volatile bool _muted;

        public AuxMixWaveProvider(
            WaveFormat waveFormat,
            IAuxiliaryAudioSource karaoke,
            IAuxiliaryAudioSource board,
            RoutingSettings routing,
            bool muted)
        {
            WaveFormat = waveFormat;
            _deviceFormat = WasapiFormatHelper.TryConvertWaveFormat(waveFormat)
                ?? throw new NotSupportedException($"Unsupported preview WaveFormat: {waveFormat}");
            _karaoke = karaoke;
            _board = board;
            _resampler.Configure(48000, _deviceFormat.SampleRate);
            UpdateVolumes(routing, muted);
        }

        public WaveFormat WaveFormat { get; }

        public void UpdateVolumes(RoutingSettings routing, bool muted)
        {
            _backingVol = (float)Math.Clamp(routing.BackingVolume, 0.0, 1.0);
            _boardVol = (float)Math.Clamp(routing.BoardVolume, 0.0, 1.0);
            _monitorVol = (float)Math.Clamp(routing.MonitorVolume, 0.0, 1.0);
            _muted = muted;
        }

        public int Read(Span<byte> buffer)
        {
            if (buffer.IsEmpty)
            {
                return 0;
            }

            if (_muted || (!_karaoke.IsActive && !_board.IsActive))
            {
                buffer.Clear();
                return buffer.Length;
            }

            var frameBytes = PcmFormatConverter.BytesPerFrame(_deviceFormat);
            var targetFrames = Math.Min(buffer.Length / frameBytes, _deviceMonoScratch.Length);
            var needed48k = Math.Clamp((int)Math.Ceiling(targetFrames * (48000.0 / _deviceFormat.SampleRate)), 1, _mix48k.Length);

            var kSpan = _kScratch.AsSpan(0, needed48k);
            var sSpan = _sScratch.AsSpan(0, needed48k);
            var mixSpan = _mix48k.AsSpan(0, needed48k);

            if (_karaoke.IsActive)
            {
                var rk = _karaoke.ReadMono48k(kSpan);
                if (rk < needed48k) kSpan[rk..].Clear();
            }
            else
            {
                kSpan.Clear();
            }

            if (_board.IsActive)
            {
                var rs = _board.ReadMono48k(sSpan);
                if (rs < needed48k) sSpan[rs..].Clear();
            }
            else
            {
                sSpan.Clear();
            }

            var bVol = _backingVol;
            var sVol = _boardVol;
            var mVol = _monitorVol;

            for (var i = 0; i < needed48k; i++)
            {
                var sum = ((kSpan[i] * bVol) + (sSpan[i] * sVol)) * mVol;
                mixSpan[i] = float.IsFinite(sum) ? Math.Clamp(sum, -Ceiling, Ceiling) : 0f;
            }

            var outFrames = _resampler.Process(mixSpan, _deviceMonoScratch.AsSpan(0, targetFrames));
            if (outFrames < targetFrames)
            {
                _deviceMonoScratch.AsSpan(outFrames, targetFrames - outFrames).Clear();
            }

            var writtenBytes = PcmFormatConverter.ConvertMonoFloatToDeviceBytes(
                _deviceMonoScratch.AsSpan(0, targetFrames),
                _deviceFormat,
                buffer[..(targetFrames * frameBytes)],
                1.0f);

            if (writtenBytes < buffer.Length)
            {
                buffer[writtenBytes..].Clear();
            }

            return buffer.Length;
        }
    }
}
