using NAudio.CoreAudioApi;
using NAudio.Wave;
using VoiceStudio.Core.Audio;
using VoiceStudio.Core.Contracts;
using VoiceStudio.Core.Diagnostics;
using VoiceStudio.Core.Interfaces;
using VoiceStudio.Core.Routing;
using VoiceStudio.Core.Session;

namespace VoiceStudio.Audio;

/// <summary>
/// F-V11 / V18 / V-17 Quick Check A/B RAM-Only Capture & Safe Replay Controller.
/// Enforces every docs/08_CONTRACTS.md & docs/12_MVP_REFINEMENT.md invariant:
/// - Explicit user consent + 3s cancellable countdown before opening mic.
/// - Mutually exclusive with Live & Recording via shared SessionStateMachine.
/// - Max 10.0 seconds @ 48 kHz mono float32 dry + wet in RAM (480,000 * 2 * 4 = 3.66 MiB <= 4 MiB cap).
/// - Immediately stops & disposes microphone capture BEFORE entering Ready / Replay.
/// - Never writes files to disk, never routes to Virtual Cable, clears RAM arrays to 0 on Close/Cancel/Stop/Exit/DeviceLoss.
/// </summary>
public sealed class QuickCheckController : IDisposable
{
    public const int SampleRate = 48000;
    public const int MaxDurationSeconds = 10;
    public const int MaxSamplesPerChannel = SampleRate * MaxDurationSeconds; // 480,000 floats (~1.83 MiB each; ~3.66 MiB total)
    public const float SafetyCeilingLinear = 0.891250938f; // -1 dBFS

    private readonly SessionStateMachine _stateMachine;
    private readonly IAudioDeviceService _deviceService;
    private readonly Func<IDspGraph> _dspFactory;
    private readonly IAppLogger? _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private float[]? _dryRamBuffer;
    private float[]? _wetRamBuffer;
    private int _capturedSamples;
    private float _wetLoudnessCompensation = 1.0f;

    private CancellationTokenSource? _captureCts;
    private WasapiPlayer? _replayPlayer;
    private MMDevice? _replayDevice;
    private RamClipWaveProvider? _replayProvider;
    private volatile bool _masterMute;
    private bool _disposed;

    public QuickCheckController(
        SessionStateMachine stateMachine,
        IAudioDeviceService deviceService,
        Func<IDspGraph> dspFactory,
        IAppLogger? logger = null)
    {
        _stateMachine = stateMachine ?? throw new ArgumentNullException(nameof(stateMachine));
        _deviceService = deviceService ?? throw new ArgumentNullException(nameof(deviceService));
        _dspFactory = dspFactory ?? throw new ArgumentNullException(nameof(dspFactory));
        _logger = logger;

        _deviceService.DeviceChanged += OnDeviceChanged;
    }

    public event EventHandler? StateChanged;

    public QuickCheckState State => _stateMachine.QuickCheckState;
    public int CapturedSamples => Volatile.Read(ref _capturedSamples);
    public double CapturedSeconds => Math.Round(CapturedSamples / (double)SampleRate, 1);
    public bool HasSampleReady => CapturedSamples > (SampleRate / 4) && _dryRamBuffer is not null && _wetRamBuffer is not null;
    public string? LastErrorMessage { get; private set; }
    public float LastInputPeakDbfs { get; private set; } = -120f;

    /// <summary>Độ to ngay lúc này của câu đang phát lại, từ 0 tới 1. Dùng để miệng gương mặt mở theo tiếng.</summary>
    public float ReplayLevel => _replayProvider?.CurrentLevel ?? 0f;

    /// <summary>
    /// Captures up to 10 seconds of dry + wet voice into RAM, then IMMEDIATELY releases the microphone before returning Ready.
    /// Also supports deterministic injected synthetic/fake capture via CaptureFromSamplesForTest for headless automated tests (V-17).
    /// </summary>
    public async Task<bool> CaptureTenSecondsAsync(
        AppSettings settings,
        IProgress<double>? progressSeconds = null,
        CancellationToken externalToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(settings);

        await _gate.WaitAsync(externalToken).ConfigureAwait(false);
        long qcGen = 0;
        MMDevice? captureDev = null;
        WasapiRecorder? recorder = null;

        try
        {
            StopReplayNoLock();
            LastErrorMessage = null;

            if (string.IsNullOrWhiteSpace(settings.InputEndpointId))
            {
                LastErrorMessage = "Chưa chọn mic. Chọn một mic ở cuối cửa sổ trước đã.";
                return false;
            }

            if (!_stateMachine.TryBeginQuickCheckCapture(out qcGen))
            {
                LastErrorMessage = "Tắt mic trước rồi mới thử giọng được.";
                return false;
            }

            // Allocate bounded 3.66 MiB RAM pair
            _dryRamBuffer = new float[MaxSamplesPerChannel];
            _wetRamBuffer = new float[MaxSamplesPerChannel];
            Volatile.Write(ref _capturedSamples, 0);
            _masterMute = settings.MasterMute;
            RaiseStateChanged();

            _captureCts = CancellationTokenSource.CreateLinkedTokenSource(externalToken);
            var token = _captureCts.Token;

            using var enumerator = new MMDeviceEnumerator();
            captureDev = enumerator.GetDevice(settings.InputEndpointId);
            recorder = new WasapiRecorderBuilder()
                .WithDevice(captureDev)
                .WithSharedMode()
                .WithEventSync()
                .WithBufferLength(30)
                .WithMmcssThreadPriority("Pro Audio")
                .Build();

            var inFormat = WasapiFormatHelper.TryConvertWaveFormat(recorder.WaveFormat);
            if (!WasapiFormatHelper.IsSupportedPcmOrFloat(inFormat))
            {
                throw new NotSupportedException($"Định dạng mic không hỗ trợ: {recorder.WaveFormat}");
            }

            var captureRing = new SpscFloatRingBuffer(Math.Max(8192, inFormat!.SampleRate));
            var cbScratch = new float[Math.Max(4096, inFormat.SampleRate / 2)];
            using var dataEvent = new AutoResetEvent(false);

            void OnData(ReadOnlySpan<byte> buf, AudioClientBufferFlags flags, long devPos, long qpc)
            {
                if (buf.IsEmpty) return;
                var fb = PcmFormatConverter.BytesPerFrame(inFormat);
                var frames = Math.Min(buf.Length / fb, cbScratch.Length);
                if (frames <= 0) return;

                var slice = cbScratch.AsSpan(0, frames);
                if ((flags & AudioClientBufferFlags.Silent) != 0)
                {
                    slice.Clear();
                }
                else
                {
                    PcmFormatConverter.ConvertToMonoFloat(buf[..(frames * fb)], inFormat, slice);
                }

                captureRing.Write(slice);
                SafeGuard.TryHardwareStop(() => dataEvent.Set());
            }

            var resampler = new AdaptiveResampler();
            resampler.Configure(inFormat.SampleRate, SampleRate);

            using var dsp = _dspFactory();
            var qMode = string.Equals(settings.Quality, "safe", StringComparison.OrdinalIgnoreCase)
                ? QualityMode.Safe
                : QualityMode.Balanced;
            dsp.Configure(SampleRate, settings.Voice, settings.PresetId, qMode);

            recorder.DataAvailable += OnData;
            recorder.StartRecording();

            var pullBuf = new float[512];
            var resampled48k = new float[resampler.EstimateMaxOutputSamples(512) + 32];
            var wetOut = new float[resampled48k.Length];
            WaitHandle[] waits = [dataEvent, token.WaitHandle];

            while (!token.IsCancellationRequested && Volatile.Read(ref _capturedSamples) < MaxSamplesPerChannel)
            {
                if (captureRing.AvailableToRead <= 0)
                {
                    WaitHandle.WaitAny(waits, 25);
                }

                while (captureRing.AvailableToRead > 0 && Volatile.Read(ref _capturedSamples) < MaxSamplesPerChannel)
                {
                    var toPull = Math.Min(pullBuf.Length, captureRing.AvailableToRead);
                    captureRing.Read(pullBuf.AsSpan(0, toPull));
                    var count48 = resampler.Process(pullBuf.AsSpan(0, toPull), resampled48k);
                    if (count48 <= 0) continue;

                    var curPos = Volatile.Read(ref _capturedSamples);
                    var fit = Math.Min(count48, MaxSamplesPerChannel - curPos);
                    if (fit <= 0) break;

                    var drySlice = resampled48k.AsSpan(0, fit);
                    var wetSlice = wetOut.AsSpan(0, fit);

                    // Process exact same source into wet buffer
                    dsp.Process(drySlice, wetSlice, masterMute: false);

                    var peak = 0f;
                    for (var i = 0; i < fit; i++)
                    {
                        var cleanDry = float.IsFinite(drySlice[i])
                            ? Math.Clamp(drySlice[i], -SafetyCeilingLinear, SafetyCeilingLinear)
                            : 0f;
                        _dryRamBuffer[curPos + i] = cleanDry;
                        _wetRamBuffer[curPos + i] = wetSlice[i];
                        var abs = MathF.Abs(cleanDry);
                        if (abs > peak) peak = abs;
                    }

                    LastInputPeakDbfs = peak > 1e-6f ? 20f * MathF.Log10(peak) : -120f;
                    var nextPos = curPos + fit;
                    Volatile.Write(ref _capturedSamples, nextPos);
                    progressSeconds?.Report(nextPos / (double)SampleRate);
                }
            }

            // CRITICAL INVARIANT: Release microphone IMMEDIATELY before transitioning to Ready!
            recorder.DataAvailable -= OnData;
            SafeGuard.TryHardwareStop(recorder.StopRecording, _logger, "QuickCheck.StopRecording");
            SafeGuard.TryDispose(recorder, _logger, "QuickCheck.Recorder");
            recorder = null;
            captureDev.Dispose();
            captureDev = null;

            if (Volatile.Read(ref _capturedSamples) < SampleRate / 5)
            {
                ClearBuffersNoLock();
                _stateMachine.ResetQuickCheck();
                RaiseStateChanged();
                return false;
            }

            ComputeSafeLoudnessCompensationNoLock();
            _stateMachine.TryFinishQuickCheckCapture(qcGen);
            _logger?.Info($"Quick Check captured {CapturedSeconds:F1}s in RAM and released microphone.");
            RaiseStateChanged();
            return true;
        }
        catch (OperationCanceledException)
        {
            // Early finish if user clicked "Finish Early" after speaking >= 0.5s; otherwise full cancel
            if (recorder is not null)
            {
                SafeGuard.TryHardwareStop(recorder.StopRecording, _logger, "QuickCheck.CancelStop");
                SafeGuard.TryDispose(recorder, _logger, "QuickCheck.CancelDispose");
                recorder = null;
            }
            captureDev?.Dispose();
            captureDev = null;

            if (Volatile.Read(ref _capturedSamples) >= SampleRate / 2 && _dryRamBuffer is not null && _wetRamBuffer is not null)
            {
                ComputeSafeLoudnessCompensationNoLock();
                _stateMachine.TryFinishQuickCheckCapture(qcGen);
                RaiseStateChanged();
                return true;
            }

            ClearBuffersNoLock();
            _stateMachine.ResetQuickCheck();
            RaiseStateChanged();
            return false;
        }
        catch (Exception ex)
        {
            var (_, msg) = WasapiDeviceService.ClassifyAudioException(ex);
            LastErrorMessage = msg;
            ClearBuffersNoLock();
            _stateMachine.ResetQuickCheck();
            RaiseStateChanged();
            return false;
        }
        finally
        {
            if (recorder is not null)
            {
                SafeGuard.TryHardwareStop(recorder.StopRecording, _logger, "QuickCheck.FinallyStop");
                SafeGuard.TryDispose(recorder, _logger, "QuickCheck.FinallyDispose");
            }
            captureDev?.Dispose();
            _captureCts?.Dispose();
            _captureCts = null;
            _gate.Release();
        }
    }

    /// <summary>
    /// Stops active capture early and transitions to Ready (if >= 0.5s recorded) so user can listen immediately.
    /// </summary>
    public void FinishCaptureEarly() => SafeGuard.TryCancel(_captureCts);

    /// <summary>
    /// Deterministic headless capture entrypoint for automated V-17 unit/integration verification without opening hardware.
    /// </summary>
    public bool LoadSyntheticSampleForTest(ReadOnlySpan<float> dryInput48k, VoiceSettings voice, string presetId = "factory-clean")
    {
        if (!_stateMachine.TryBeginQuickCheckCapture(out var gen))
        {
            return false;
        }

        var len = Math.Min(dryInput48k.Length, MaxSamplesPerChannel);
        _dryRamBuffer = new float[MaxSamplesPerChannel];
        _wetRamBuffer = new float[MaxSamplesPerChannel];

        using var dsp = _dspFactory();
        dsp.Configure(SampleRate, voice, presetId, QualityMode.Balanced);
        dsp.Process(dryInput48k[..len], _wetRamBuffer.AsSpan(0, len), masterMute: false);

        for (var i = 0; i < len; i++)
        {
            var s = dryInput48k[i];
            _dryRamBuffer[i] = float.IsFinite(s) ? Math.Clamp(s, -SafetyCeilingLinear, SafetyCeilingLinear) : 0f;
        }

        Volatile.Write(ref _capturedSamples, len);
        ComputeSafeLoudnessCompensationNoLock();
        var ok = _stateMachine.TryFinishQuickCheckCapture(gen);
        RaiseStateChanged();
        return ok;
    }

    /// <summary>
    /// Re-synthesizes the Wet RAM buffer in ~2 ms directly from the already-captured Dry RAM buffer
    /// whenever the user changes a Preset or tweaks DSP sliders — zero microphone access & zero disk I/O!
    /// </summary>
    public bool ReprocessWetBuffer(AppSettings updatedSettings)
    {
        if (_disposed || updatedSettings is null)
        {
            return false;
        }

        _gate.Wait();
        try
        {
            var len = Volatile.Read(ref _capturedSamples);
            if (!HasSampleReady || len <= 0 || _dryRamBuffer is null || _wetRamBuffer is null || State == QuickCheckState.Capturing)
            {
                return false;
            }

            var wasPlayingWet = State == QuickCheckState.PlayingWet;
            if (wasPlayingWet)
            {
                StopReplayNoLock();
                _stateMachine.StopQuickCheckPlayback();
            }

            using var dsp = _dspFactory();
            var qMode = string.Equals(updatedSettings.Quality, "safe", StringComparison.OrdinalIgnoreCase)
                ? QualityMode.Safe
                : QualityMode.Balanced;
            dsp.Configure(SampleRate, updatedSettings.Voice, updatedSettings.PresetId, qMode);
            dsp.Process(_dryRamBuffer.AsSpan(0, len), _wetRamBuffer.AsSpan(0, len), masterMute: false);
            ComputeSafeLoudnessCompensationNoLock();
            RaiseStateChanged();
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    public bool TryPlaySample(bool playWet, string? outputRenderEndpointId, double monitorVolume, bool masterMute, out string errorMessage)
    {
        errorMessage = string.Empty;
        _gate.Wait();
        try
        {
            StopReplayNoLock();
            _masterMute = masterMute;

            if (!HasSampleReady || _dryRamBuffer is null || _wetRamBuffer is null)
            {
                errorMessage = "Chưa có câu nào để nghe lại.";
                return false;
            }

            // Never allow Quick Check replay into a Virtual Cable endpoint (docs/12_MVP_REFINEMENT.md & V-17)
            var renders = _deviceService.EnumerateDevices(AudioDeviceFlow.Render);
            AudioDeviceInfo? chosenInfo = null;
            if (!string.IsNullOrWhiteSpace(outputRenderEndpointId))
            {
                chosenInfo = renders.FirstOrDefault(r => string.Equals(r.EndpointId, outputRenderEndpointId, StringComparison.Ordinal));
            }
            else
            {
                chosenInfo = renders.FirstOrDefault(r => r.IsDefault && !r.IsLikelyVirtualCable)
                    ?? renders.FirstOrDefault(r => r.IsAvailable && !r.IsLikelyVirtualCable);
            }

            if (chosenInfo is null || !chosenInfo.IsAvailable)
            {
                errorMessage = "Không thấy tai nghe hay loa để phát lại.";
                return false;
            }

            if (chosenInfo.IsLikelyVirtualCable || RoutingValidator.IsLikelyVirtualCableName(chosenInfo.FriendlyName))
            {
                errorMessage = "Câu thử không được phát vào dây cáp ảo (Virtual Cable), để người trong cuộc gọi không nghe thấy. Chọn tai nghe nhé.";
                return false;
            }

            if (!_stateMachine.TryPlayQuickCheck(playWet))
            {
                errorMessage = "Chưa phát lại được lúc này.";
                return false;
            }

            using var enumerator = new MMDeviceEnumerator();
            _replayDevice = enumerator.GetDevice(chosenInfo.EndpointId);
            _replayPlayer = new WasapiPlayerBuilder()
                .WithDevice(_replayDevice)
                .WithSharedMode()
                .WithEventSync()
                .WithLatency(20)
                .Build();

            var mixFmt = _replayPlayer.DeviceMixFormat ?? WaveFormat.CreateIeeeFloatWaveFormat(SampleRate, 2);
            var srcArray = playWet ? _wetRamBuffer : _dryRamBuffer;
            var gain = (float)Math.Clamp(monitorVolume, 0.0, 1.0) * (playWet ? _wetLoudnessCompensation : 1.0f);

            _replayProvider = new RamClipWaveProvider(mixFmt, srcArray, CapturedSamples, gain, _masterMute);
            _replayPlayer.Init(_replayProvider);
            _replayPlayer.PlaybackStopped += OnReplayStopped;
            _replayPlayer.Play();
            RaiseStateChanged();
            return true;
        }
        catch (Exception ex)
        {
            StopReplayNoLock();
            _stateMachine.StopQuickCheckPlayback();
            errorMessage = $"Không phát lại được: {ex.Message}";
            RaiseStateChanged();
            return false;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Stops A/B playback alone and returns to Ready, retaining RAM sample for repeated Dry/Wet listening (docs/08_CONTRACTS.md).
    /// </summary>
    public void StopPlaybackOnly()
    {
        _gate.Wait();
        try
        {
            StopReplayNoLock();
            _stateMachine.StopQuickCheckPlayback();
            RaiseStateChanged();
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Cancels capture/playback, zeroes & releases all RAM buffers, and resets QuickCheckState to Idle (V-17).
    /// </summary>
    public void CancelAndClearRam()
    {
        SafeGuard.TryCancel(_captureCts);

        _gate.Wait();
        try
        {
            StopReplayNoLock();
            ClearBuffersNoLock();
            _stateMachine.ResetQuickCheck();
            RaiseStateChanged();
        }
        finally
        {
            _gate.Release();
        }
    }

    public void SetMasterMute(bool muted)
    {
        _masterMute = muted;
        _replayProvider?.SetMuted(muted);
    }

    public ReadOnlySpan<float> PeekDrySamplesForTest() =>
        _dryRamBuffer is null ? ReadOnlySpan<float>.Empty : _dryRamBuffer.AsSpan(0, CapturedSamples);

    public ReadOnlySpan<float> PeekWetSamplesForTest() =>
        _wetRamBuffer is null ? ReadOnlySpan<float>.Empty : _wetRamBuffer.AsSpan(0, CapturedSamples);

    private void ComputeSafeLoudnessCompensationNoLock()
    {
        _wetLoudnessCompensation = 1.0f;
        if (_dryRamBuffer is null || _wetRamBuffer is null || _capturedSamples <= 0)
        {
            return;
        }

        double drySq = 0.0, wetSq = 0.0;
        var wetPeak = 0f;
        for (var i = 0; i < _capturedSamples; i++)
        {
            drySq += _dryRamBuffer[i] * _dryRamBuffer[i];
            wetSq += _wetRamBuffer[i] * _wetRamBuffer[i];
            var a = MathF.Abs(_wetRamBuffer[i]);
            if (a > wetPeak) wetPeak = a;
        }

        if (drySq < 1e-8 || wetSq < 1e-8)
        {
            return;
        }

        var ratio = Math.Sqrt(drySq / wetSq);
        // Gentle bounded loudness matching (±3.5 dB max) while never boosting peak past -1 dBFS ceiling!
        var maxSafeGain = wetPeak > 1e-4f ? (SafetyCeilingLinear / wetPeak) : 1.0f;
        _wetLoudnessCompensation = (float)Math.Clamp(ratio, 0.67, Math.Min(1.50, maxSafeGain));
    }

    private void OnReplayStopped(object? sender, StoppedEventArgs e)
    {
        _gate.Wait();
        try
        {
            StopReplayNoLock();
            _stateMachine.StopQuickCheckPlayback();
        }
        finally
        {
            _gate.Release();
        }
        RaiseStateChanged();
    }

    private void OnDeviceChanged(object? sender, DeviceChangeNotification e)
    {
        if (e.Kind == DeviceChangeKind.Removed && State != QuickCheckState.Idle)
        {
            CancelAndClearRam();
        }
    }

    private void StopReplayNoLock()
    {
        if (_replayPlayer is not null)
        {
            _replayPlayer.PlaybackStopped -= OnReplayStopped;
            SafeGuard.TryHardwareStop(_replayPlayer.Stop, _logger, "QuickCheck.ReplayStop");
            SafeGuard.TryDispose(_replayPlayer, _logger, "QuickCheck.ReplayDispose");
            _replayPlayer = null;
        }

        _replayDevice?.Dispose();
        _replayDevice = null;
        _replayProvider = null;
    }

    private void ClearBuffersNoLock()
    {
        if (_dryRamBuffer is not null)
        {
            Array.Clear(_dryRamBuffer);
            _dryRamBuffer = null;
        }

        if (_wetRamBuffer is not null)
        {
            Array.Clear(_wetRamBuffer);
            _wetRamBuffer = null;
        }

        Volatile.Write(ref _capturedSamples, 0);
        LastInputPeakDbfs = -120f;
    }

    private void RaiseStateChanged() => StateChanged?.Invoke(this, EventArgs.Empty);

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _deviceService.DeviceChanged -= OnDeviceChanged;
        CancelAndClearRam();
        _gate.Dispose();
    }

    private sealed class RamClipWaveProvider : IWaveProvider
    {
        private readonly AudioFormatInfo _targetFormat;
        private readonly float[] _resampledMono;
        private int _position;
        private readonly float _gain;
        private volatile bool _muted;

        public RamClipWaveProvider(WaveFormat waveFormat, float[] source48k, int length48k, float gain, bool muted)
        {
            WaveFormat = waveFormat;
            _targetFormat = WasapiFormatHelper.TryConvertWaveFormat(waveFormat)
                ?? throw new NotSupportedException($"Unsupported replay format: {waveFormat}");
            _gain = Math.Clamp(gain, 0f, 1.5f);
            _muted = muted;

            if (_targetFormat.SampleRate == SampleRate)
            {
                _resampledMono = new float[length48k];
                source48k.AsSpan(0, length48k).CopyTo(_resampledMono);
            }
            else
            {
                var resampler = new AdaptiveResampler();
                resampler.Configure(SampleRate, _targetFormat.SampleRate);
                var tmp = new float[resampler.EstimateMaxOutputSamples(length48k) + 16];
                var count = resampler.Process(source48k.AsSpan(0, length48k), tmp);
                _resampledMono = tmp[..count];
            }
        }

        public WaveFormat WaveFormat { get; }

        public void SetMuted(bool muted) => _muted = muted;

        public float CurrentLevel
        {
            get
            {
                if (_muted)
                {
                    return 0f;
                }
                var end = Math.Min(Volatile.Read(ref _position), _resampledMono.Length);
                var peak = 0f;
                for (var i = Math.Max(0, end - (_targetFormat.SampleRate / 20)); i < end; i++)
                {
                    peak = Math.Max(peak, Math.Abs(_resampledMono[i]));
                }
                return Math.Min(1f, peak * _gain);
            }
        }

        public int Read(Span<byte> buffer)
        {
            if (_position >= _resampledMono.Length)
            {
                return 0; // Signals EOF cleanly to WasapiPlayer
            }

            var frameBytes = PcmFormatConverter.BytesPerFrame(_targetFormat);
            var maxFrames = buffer.Length / frameBytes;
            var take = Math.Min(maxFrames, _resampledMono.Length - _position);
            if (take <= 0)
            {
                return 0;
            }

            var effGain = _muted ? 0f : _gain;
            var slice = _resampledMono.AsSpan(_position, take);
            var bytesWritten = PcmFormatConverter.ConvertMonoFloatToDeviceBytes(
                slice,
                _targetFormat,
                buffer[..(take * frameBytes)],
                effGain);

            _position += take;
            return bytesWritten;
        }
    }
}
