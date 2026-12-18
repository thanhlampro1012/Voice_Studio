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
/// Production WASAPI Shared-Mode Event-Driven Real-Time Audio Session Controller.
/// Implements docs/03_ARCHITECTURE.md & docs/08_CONTRACTS.md invariants:
/// - Zero allocations & zero blocking locks in capture/render callbacks.
/// - Independent bounded SPSC ring buffers per route (Capture, Monitor, Virtual Cable).
/// - Adaptive ±0.5% clock-drift compensation per output route.
/// - Serialized Start/Stop/Error lifecycle with clean handle release and device-loss recovery.
/// </summary>
public sealed class WasapiAudioSession : IAudioSession
{
    public const int CanonicalSampleRate = 48000;
    private const float ClipThresholdLinear = 0.889f; // near -1 dBFS limiter threshold

    private readonly IAudioDeviceService _deviceService;
    private readonly IDspGraph _dspGraph;
    private readonly IAppLogger? _logger;
    private readonly SessionStateMachine _stateMachine = new();
    private readonly SemaphoreSlim _lifecycleGate = new(1, 1);
    private readonly object _configSwapLock = new();

    // Optional auxiliary sources & recording writer wired in M3/M4
    private volatile IAuxiliaryAudioSource? _backingSource;
    private volatile IAuxiliaryAudioSource? _soundboardSource;
    private volatile IRecorder? _recorder;

    // Immutable atomic configuration snapshot swapped at DSP block boundaries
    private volatile AppSettings _activeSettings = AppSettings.CreateDefault();
    private volatile bool _pendingDspReconfigure;
    private volatile bool _micMute;
    private volatile bool _bypass;
    private string? _defaultChangedWarning;

    // Active runtime handles (owned under _lifecycleGate)
    private MMDevice? _captureDevice;
    private MMDevice? _monitorDevice;
    private MMDevice? _cableDevice;
    private WasapiRecorder? _recorderHw;
    private WasapiPlayer? _monitorPlayer;
    private WasapiPlayer? _cablePlayer;
    private RingBufferWaveProvider? _monitorWaveProvider;
    private RingBufferWaveProvider? _cableWaveProvider;

    private SpscFloatRingBuffer? _captureRing;
    private SpscFloatRingBuffer? _monitorRing;
    private SpscFloatRingBuffer? _cableRing;
    private float[] _captureCallbackScratch = new float[16384];

    private CancellationTokenSource? _workerCts;
    private AutoResetEvent? _workSignal;
    private Thread? _dspWorkerThread;

    // Atomic telemetry snapshot
    private volatile MeterSnapshot _currentMeter = MeterSnapshot.Silent;
    private long _clipCount;
    private bool _disposed;

    public WasapiAudioSession(
        IAudioDeviceService deviceService,
        IDspGraph dspGraph,
        IAppLogger? logger = null)
    {
        _deviceService = deviceService ?? throw new ArgumentNullException(nameof(deviceService));
        _dspGraph = dspGraph ?? throw new ArgumentNullException(nameof(dspGraph));
        _logger = logger;

        _deviceService.DeviceChanged += OnSystemDeviceChanged;
    }

    public event EventHandler? StateChanged;
    public event EventHandler<string>? RuntimeWarning;

    public EngineState State => _stateMachine.EngineState;
    public RecordState RecordState => _recorder?.State ?? _stateMachine.RecordState;
    public QuickCheckState QuickCheckState => _stateMachine.QuickCheckState;
    public bool MasterMute => _stateMachine.MasterMute;
    public bool MicMute => _micMute;
    public bool Bypass => _bypass;
    public AudioErrorCode LastError => _stateMachine.LastError;
    public string? LastErrorMessage => _stateMachine.LastErrorMessage;
    public string? DefaultChangedWarning => _defaultChangedWarning;
    public MeterSnapshot CurrentMeter => _currentMeter;
    public PitchTelemetry CurrentPitch => _dspGraph.LatestPitchTelemetry;
    public SessionStateMachine StateMachine => _stateMachine;

    public AudioFormatInfo? NegotiatedInputFormat { get; private set; }
    public AudioFormatInfo? NegotiatedMonitorFormat { get; private set; }
    public AudioFormatInfo? NegotiatedCableFormat { get; private set; }

    public void AttachAuxiliarySources(
        IAuxiliaryAudioSource? backingSource,
        IAuxiliaryAudioSource? soundboardSource,
        IRecorder? recorder)
    {
        _backingSource = backingSource;
        _soundboardSource = soundboardSource;
        _recorder = recorder;
    }

    public async Task<bool> StartAsync(AppSettings settings, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(settings);

        await _lifecycleGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var validation = SettingsValidator.ValidateAndNormalize(settings);
            if (!validation.IsValid)
            {
                _stateMachine.Fail(validation.ErrorCode, validation.Message);
                RaiseStateChanged();
                return false;
            }

            var normalized = validation.Settings;
            var captureList = _deviceService.EnumerateDevices(AudioDeviceFlow.Capture);
            var renderList = _deviceService.EnumerateDevices(AudioDeviceFlow.Render);
            var routeCheck = RoutingValidator.ValidateLiveRoutes(normalized, captureList, renderList);
            if (!routeCheck.IsValid)
            {
                _stateMachine.Fail(routeCheck.ErrorCode, routeCheck.Message);
                RaiseStateChanged();
                return false;
            }

            if (!_stateMachine.TryBeginStart(out var generation))
            {
                return false;
            }

            RaiseStateChanged();

            try
            {
                _defaultChangedWarning = null;
                _activeSettings = normalized;
                _stateMachine.SetMasterMute(normalized.MasterMute);
                Interlocked.Exchange(ref _clipCount, 0);

                var isSafe = string.Equals(normalized.Quality, "safe", StringComparison.OrdinalIgnoreCase);
                var qualityMode = isSafe ? QualityMode.Safe : QualityMode.Balanced;
                var targetBufferMs = isSafe ? 32 : 16;

                using var enumerator = new MMDeviceEnumerator();

                // 1. Open Capture Endpoint
                _captureDevice = enumerator.GetDevice(normalized.InputEndpointId!);
                _recorderHw = new WasapiRecorderBuilder()
                    .WithDevice(_captureDevice)
                    .WithSharedMode()
                    .WithEventSync()
                    .WithBufferLength(targetBufferMs * 2)
                    .WithMmcssThreadPriority("Pro Audio")
                    .WithLowLatency(!isSafe)
                    .Build();

                var inputFormat = WasapiFormatHelper.TryConvertWaveFormat(_recorderHw.WaveFormat);
                if (!WasapiFormatHelper.IsSupportedPcmOrFloat(inputFormat))
                {
                    throw new NotSupportedException($"Định dạng mic không được hỗ trợ: {_recorderHw.WaveFormat}");
                }

                NegotiatedInputFormat = inputFormat;
                var captureRingSamples = Math.Max(4096, (int)(inputFormat!.SampleRate * 0.22)); // ~220 ms bounded ring
                _captureRing = new SpscFloatRingBuffer(captureRingSamples);
                _captureCallbackScratch = new float[Math.Max(8192, inputFormat.SampleRate / 2)];

                // 2. Open Monitor Render Endpoint (optional, OFF by default)
                NegotiatedMonitorFormat = null;
                if (normalized.MonitorEnabled && !string.IsNullOrWhiteSpace(normalized.MonitorEndpointId))
                {
                    _monitorDevice = enumerator.GetDevice(normalized.MonitorEndpointId);
                    _monitorPlayer = new WasapiPlayerBuilder()
                        .WithDevice(_monitorDevice)
                        .WithSharedMode()
                        .WithEventSync()
                        .WithLatency(targetBufferMs)
                        .WithMmcssThreadPriority("Pro Audio")
                        .WithLowLatency(!isSafe)
                        .Build();

                    var monMixFormat = _monitorPlayer.DeviceMixFormat
                        ?? WaveFormat.CreateIeeeFloatWaveFormat(CanonicalSampleRate, 2);
                    var monInfo = WasapiFormatHelper.TryConvertWaveFormat(monMixFormat);
                    if (!WasapiFormatHelper.IsSupportedPcmOrFloat(monInfo))
                    {
                        throw new NotSupportedException($"Định dạng tai nghe Monitor không hỗ trợ: {monMixFormat}");
                    }

                    NegotiatedMonitorFormat = monInfo;
                    var monRingSamples = Math.Max(4096, (int)(monInfo!.SampleRate * 0.20)); // 200 ms bounded ring
                    _monitorRing = new SpscFloatRingBuffer(
                        monRingSamples,
                        maxLagSamples: (int)(monInfo.SampleRate * (isSafe ? 0.12 : 0.08)),
                        targetLagSamples: (int)(monInfo.SampleRate * (isSafe ? 0.04 : 0.025)));

                    // Prefill tiny silence cushion (~12 ms) so event-driven render starts without initial underrun
                    var prefill = new float[Math.Clamp((int)(monInfo.SampleRate * 0.012), 128, 2048)];
                    _monitorRing.Write(prefill);

                    _monitorWaveProvider = new RingBufferWaveProvider(monMixFormat, _monitorRing, (float)normalized.Routing.MonitorVolume);
                    _monitorWaveProvider.SetMuted(normalized.MasterMute);
                    _monitorPlayer.Init(_monitorWaveProvider);
                    _monitorPlayer.PlaybackStopped += OnRenderPlaybackStopped;
                }

                // 3. Open Virtual Cable Render Endpoint (optional, OFF by default)
                NegotiatedCableFormat = null;
                if (normalized.VirtualRouteEnabled && !string.IsNullOrWhiteSpace(normalized.VirtualRenderEndpointId))
                {
                    _cableDevice = enumerator.GetDevice(normalized.VirtualRenderEndpointId);
                    _cablePlayer = new WasapiPlayerBuilder()
                        .WithDevice(_cableDevice)
                        .WithSharedMode()
                        .WithEventSync()
                        .WithLatency(targetBufferMs)
                        .WithMmcssThreadPriority("Pro Audio")
                        .WithLowLatency(!isSafe)
                        .Build();

                    var cableMixFormat = _cablePlayer.DeviceMixFormat
                        ?? WaveFormat.CreateIeeeFloatWaveFormat(CanonicalSampleRate, 2);
                    var cableInfo = WasapiFormatHelper.TryConvertWaveFormat(cableMixFormat);
                    if (!WasapiFormatHelper.IsSupportedPcmOrFloat(cableInfo))
                    {
                        throw new NotSupportedException($"Định dạng Virtual Cable không hỗ trợ: {cableMixFormat}");
                    }

                    NegotiatedCableFormat = cableInfo;
                    var cableRingSamples = Math.Max(4096, (int)(cableInfo!.SampleRate * 0.20));
                    _cableRing = new SpscFloatRingBuffer(
                        cableRingSamples,
                        maxLagSamples: (int)(cableInfo.SampleRate * (isSafe ? 0.12 : 0.08)),
                        targetLagSamples: (int)(cableInfo.SampleRate * (isSafe ? 0.04 : 0.025)));

                    var prefill = new float[Math.Clamp((int)(cableInfo.SampleRate * 0.012), 128, 2048)];
                    _cableRing.Write(prefill);

                    _cableWaveProvider = new RingBufferWaveProvider(cableMixFormat, _cableRing, 1.0f);
                    _cableWaveProvider.SetMuted(normalized.MasterMute);
                    _cablePlayer.Init(_cableWaveProvider);
                    _cablePlayer.PlaybackStopped += OnRenderPlaybackStopped;
                }

                // 4. Configure DSP Graph & launch dedicated DSP worker
                _dspGraph.Reset();
                _dspGraph.Bypass = _bypass;
                _dspGraph.Configure(CanonicalSampleRate, normalized.Voice, normalized.PresetId, qualityMode);
                _pendingDspReconfigure = false;

                _workSignal = new AutoResetEvent(false);
                _workerCts = new CancellationTokenSource();
                var blockSize = isSafe ? 512 : 256;

                _dspWorkerThread = new Thread(() => RunDspWorkerLoop(blockSize, _workerCts.Token))
                {
                    Name = "VoiceStudio.DspWorker",
                    IsBackground = true,
                    Priority = ThreadPriority.AboveNormal
                };
                _dspWorkerThread.Start();

                // 5. Subscribe capture callbacks & start hardware streams
                _recorderHw.DataAvailable += OnCaptureDataAvailable;
                _recorderHw.RecordingStopped += OnCaptureRecordingStopped;

                _deviceService.StartWatching();
                _monitorPlayer?.Play();
                _cablePlayer?.Play();
                _recorderHw.StartRecording();

                if (!_stateMachine.TryCompleteStart(generation))
                {
                    await CleanupResourcesCoreAsync().ConfigureAwait(false);
                    return false;
                }

                _logger?.Info($"Live session started: In={NegotiatedInputFormat}, Mon={NegotiatedMonitorFormat?.ToString() ?? "OFF"}, Cable={NegotiatedCableFormat?.ToString() ?? "OFF"}, Quality={qualityMode}.");
                RaiseStateChanged();
                return true;
            }
            catch (Exception ex)
            {
                await CleanupResourcesCoreAsync().ConfigureAwait(false);
                var (code, msg) = ex is NotSupportedException
                    ? (AudioErrorCode.FormatUnsupported, ex.Message)
                    : WasapiDeviceService.ClassifyAudioException(ex);
                _logger?.Error($"Failed to start audio session: {ex.Message}", code);
                _stateMachine.Fail(code, msg);
                RaiseStateChanged();
                return false;
            }
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_disposed)
        {
            return;
        }

        await _lifecycleGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!_stateMachine.TryBeginStop())
            {
                await CleanupResourcesCoreAsync().ConfigureAwait(false);
                _currentMeter = MeterSnapshot.Silent;
                return;
            }

            RaiseStateChanged();
            await CleanupResourcesCoreAsync().ConfigureAwait(false);
            _currentMeter = MeterSnapshot.Silent;
            _stateMachine.CompleteStop();
            _logger?.Info("Live audio session stopped and all hardware handles released.");
            RaiseStateChanged();
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    public void UpdateSettings(AppSettings settings)
    {
        if (settings is null)
        {
            return;
        }

        var validation = SettingsValidator.ValidateAndNormalize(settings);
        if (!validation.IsValid)
        {
            return;
        }

        lock (_configSwapLock)
        {
            _activeSettings = validation.Settings;
            _monitorWaveProvider?.SetVolume(validation.Settings.Routing.MonitorVolume);
            _pendingDspReconfigure = true;
        }
    }

    public void SetMasterMute(bool muted)
    {
        _stateMachine.SetMasterMute(muted);
        _monitorWaveProvider?.SetMuted(muted);
        _cableWaveProvider?.SetMuted(muted);
        RaiseStateChanged();
    }

    public void SetMicMute(bool muted)
    {
        _micMute = muted;
        RaiseStateChanged();
    }

    public void SetBypass(bool bypass)
    {
        _bypass = bypass;
        _dspGraph.Bypass = bypass;
        RaiseStateChanged();
    }

    public void ResetClipCounter()
    {
        Interlocked.Exchange(ref _clipCount, 0);
        var cur = _currentMeter;
        _currentMeter = cur with { ClipCount = 0 };
    }

    /// <summary>
    /// Validates and hot-rebinds WASAPI capture/render endpoints if hardware route topology changes while Live (V-08).
    /// Immediately stops & enters Error state if the new route introduces a feedback loop or missing device.
    /// </summary>
    public async Task<bool> RebindRoutesIfLiveAsync(AppSettings updatedSettings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(updatedSettings);

        if (State != EngineState.Live)
        {
            UpdateSettings(updatedSettings);
            return true;
        }

        var prev = _activeSettings;
        var topologyChanged =
            !string.Equals(prev.InputEndpointId, updatedSettings.InputEndpointId, StringComparison.Ordinal) ||
            prev.MonitorEnabled != updatedSettings.MonitorEnabled ||
            !string.Equals(prev.MonitorEndpointId, updatedSettings.MonitorEndpointId, StringComparison.Ordinal) ||
            prev.VirtualRouteEnabled != updatedSettings.VirtualRouteEnabled ||
            !string.Equals(prev.VirtualRenderEndpointId, updatedSettings.VirtualRenderEndpointId, StringComparison.Ordinal) ||
            !string.Equals(prev.Quality, updatedSettings.Quality, StringComparison.OrdinalIgnoreCase);

        if (!topologyChanged)
        {
            UpdateSettings(updatedSettings);
            return true;
        }

        // Validate new route BEFORE rebinding: if user created a loop while Live (V-08), stop safely and surface error!
        var validation = SettingsValidator.ValidateAndNormalize(updatedSettings);
        var captures = _deviceService.EnumerateDevices(AudioDeviceFlow.Capture);
        var renders = _deviceService.EnumerateDevices(AudioDeviceFlow.Render);
        var routeCheck = RoutingValidator.ValidateLiveRoutes(validation.Settings, captures, renders);

        if (!validation.IsValid || !routeCheck.IsValid)
        {
            var errCode = !validation.IsValid ? validation.ErrorCode : routeCheck.ErrorCode;
            var errMsg = !validation.IsValid ? validation.Message : routeCheck.Message;
            await HandleRuntimeDeviceFaultAsync(errCode, errMsg).ConfigureAwait(false);
            return false;
        }

        // Valid topology change while Live: stop current WASAPI handles cleanly and immediately reopen with new settings
        await StopAsync(cancellationToken).ConfigureAwait(false);
        return await StartAsync(validation.Settings, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// WASAPI event-driven capture callback: ZERO heap allocation, ZERO blocking locks, ZERO logging/UI.
    /// </summary>
    private void OnCaptureDataAvailable(ReadOnlySpan<byte> buffer, AudioClientBufferFlags flags, long devicePosition, long qpcPosition)
    {
        var ring = _captureRing;
        var format = NegotiatedInputFormat;
        if (ring is null || format is null || buffer.IsEmpty)
        {
            return;
        }

        var frameBytes = PcmFormatConverter.BytesPerFrame(format);
        var totalFrames = buffer.Length / frameBytes;
        if (totalFrames <= 0)
        {
            return;
        }

        var scratch = _captureCallbackScratch;
        var remainingFrames = totalFrames;
        var byteOffset = 0;
        var isSilentFlag = (flags & AudioClientBufferFlags.Silent) != 0 || _micMute;

        while (remainingFrames > 0)
        {
            var chunkFrames = Math.Min(remainingFrames, scratch.Length);
            var monoSlice = scratch.AsSpan(0, chunkFrames);

            if (isSilentFlag)
            {
                monoSlice.Clear();
            }
            else
            {
                var byteSlice = buffer.Slice(byteOffset, chunkFrames * frameBytes);
                PcmFormatConverter.ConvertToMonoFloat(byteSlice, format, monoSlice);
            }

            ring.Write(monoSlice);
            byteOffset += chunkFrames * frameBytes;
            remainingFrames -= chunkFrames;
        }

        _workSignal?.Set();
    }

    /// <summary>
    /// Dedicated single-owner DSP & multi-route mixing worker thread.
    /// All buffers are pre-allocated once on thread startup -> zero GC pressure during steady-state streaming.
    /// </summary>
    private void RunDspWorkerLoop(int canonicalBlockSize, CancellationToken token)
    {
        var inFormat = NegotiatedInputFormat;
        var captureRing = _captureRing;
        var signal = _workSignal;
        if (inFormat is null || captureRing is null || signal is null)
        {
            return;
        }

        // Compute capture pull block size corresponding to canonicalBlockSize at 48 kHz
        var captureBlockSize = Math.Max(64, (int)Math.Round(canonicalBlockSize * (inFormat.SampleRate / (double)CanonicalSampleRate)));

        var inResampler = new AdaptiveResampler();
        inResampler.Configure(inFormat.SampleRate, CanonicalSampleRate);

        var monResampler = new AdaptiveResampler();
        if (NegotiatedMonitorFormat is not null)
        {
            monResampler.Configure(CanonicalSampleRate, NegotiatedMonitorFormat.SampleRate);
        }

        var cableResampler = new AdaptiveResampler();
        if (NegotiatedCableFormat is not null)
        {
            cableResampler.Configure(CanonicalSampleRate, NegotiatedCableFormat.SampleRate);
        }

        // Pre-allocate all processing spans once outside loop
        var rawCaptureBuf = new float[captureBlockSize];
        var canonicalInBuf = new float[inResampler.EstimateMaxOutputSamples(captureBlockSize) + 32];
        var wetVoiceBuf = new float[canonicalInBuf.Length];
        var backingBuf = new float[canonicalInBuf.Length];
        var boardBuf = new float[canonicalInBuf.Length];
        var monitorMixBuf = new float[canonicalInBuf.Length];
        var cableMixBuf = new float[canonicalInBuf.Length];
        var recordMixBuf = new float[canonicalInBuf.Length];
        var monitorResampledBuf = new float[Math.Max(2048, monResampler.EstimateMaxOutputSamples(canonicalInBuf.Length))];
        var cableResampledBuf = new float[Math.Max(2048, cableResampler.EstimateMaxOutputSamples(canonicalInBuf.Length))];

        WaitHandle[] waits = [signal, token.WaitHandle];
        var meterDecimator = 0;

        while (!token.IsCancellationRequested)
        {
            if (captureRing.AvailableToRead < captureBlockSize)
            {
                var signaled = WaitHandle.WaitAny(waits, 15);
                if (signaled == 1 || token.IsCancellationRequested)
                {
                    break;
                }
            }

            // Apply atomic settings update at block boundary
            if (_pendingDspReconfigure)
            {
                var snap = _activeSettings;
                var qMode = string.Equals(snap.Quality, "safe", StringComparison.OrdinalIgnoreCase)
                    ? QualityMode.Safe
                    : QualityMode.Balanced;
                _dspGraph.Bypass = _bypass;
                _dspGraph.Configure(CanonicalSampleRate, snap.Voice, snap.PresetId, qMode);
                _pendingDspReconfigure = false;
            }

            while (!token.IsCancellationRequested && captureRing.AvailableToRead >= captureBlockSize)
            {
                captureRing.Read(rawCaptureBuf);
                var frames48k = inResampler.Process(rawCaptureBuf, canonicalInBuf);
                if (frames48k <= 0)
                {
                    continue;
                }

                var drySpan = canonicalInBuf.AsSpan(0, frames48k);
                var wetSpan = wetVoiceBuf.AsSpan(0, frames48k);
                var masterMute = _stateMachine.MasterMute;
                var snap = _activeSettings;

                // Measure dry input level
                ComputePeakAndRmsDbfs(drySpan, out var inPeakDb, out var inRmsDb, out _);

                // Run core voice DSP chain (includes safety limiter -1 dBFS even on Bypass)
                _dspGraph.Process(drySpan, wetSpan, masterMute);

                // Read optional auxiliary 48kHz mono sources (never run pitch correction on backing/soundboard!)
                var backingSpan = backingBuf.AsSpan(0, frames48k);
                var hasBacking = false;
                var backingSrc = _backingSource;
                if (backingSrc is not null && backingSrc.IsActive)
                {
                    var readB = backingSrc.ReadMono48k(backingSpan);
                    if (readB < frames48k)
                    {
                        backingSpan[readB..].Clear();
                    }
                    hasBacking = readB > 0;
                }
                else
                {
                    backingSpan.Clear();
                }

                var boardSpan = boardBuf.AsSpan(0, frames48k);
                var hasBoard = false;
                var boardSrc = _soundboardSource;
                if (boardSrc is not null && boardSrc.IsActive)
                {
                    var readS = boardSrc.ReadMono48k(boardSpan);
                    if (readS < frames48k)
                    {
                        boardSpan[readS..].Clear();
                    }
                    hasBoard = readS > 0;
                }
                else
                {
                    boardSpan.Clear();
                }

                // Route 1: Monitor = Wet Voice + Backing + Soundboard (per docs/08_CONTRACTS.md)
                if (_monitorRing is not null)
                {
                    var monMix = monitorMixBuf.AsSpan(0, frames48k);
                    RouteMixMatrix.MixMonitorRoute(
                        wetSpan,
                        hasBacking ? backingSpan : ReadOnlySpan<float>.Empty,
                        hasBoard ? boardSpan : ReadOnlySpan<float>.Empty,
                        snap.Routing,
                        masterMute,
                        monMix);
                    monResampler.UpdateDriftFromFillRatio(_monitorRing.FillRatio, targetFillRatio: 0.25);
                    var monOutCount = monResampler.Process(monMix, monitorResampledBuf);
                    if (monOutCount > 0)
                    {
                        _monitorRing.Write(monitorResampledBuf.AsSpan(0, monOutCount));
                    }
                }

                // Route 2: Virtual Cable = Wet Voice default + opt-in Backing / Soundboard
                if (_cableRing is not null)
                {
                    var cabMix = cableMixBuf.AsSpan(0, frames48k);
                    RouteMixMatrix.MixCableRoute(
                        wetSpan,
                        hasBacking ? backingSpan : ReadOnlySpan<float>.Empty,
                        hasBoard ? boardSpan : ReadOnlySpan<float>.Empty,
                        snap.Routing,
                        masterMute,
                        cabMix);
                    cableResampler.UpdateDriftFromFillRatio(_cableRing.FillRatio, targetFillRatio: 0.25);
                    var cabOutCount = cableResampler.Process(cabMix, cableResampledBuf);
                    if (cabOutCount > 0)
                    {
                        _cableRing.Write(cableResampledBuf.AsSpan(0, cabOutCount));
                    }
                }

                // Route 3: WAV Recorder = Wet Voice default + opt-in Backing / Soundboard
                var rec = _recorder;
                if (rec is not null && rec.State == RecordState.Recording)
                {
                    var recMix = recordMixBuf.AsSpan(0, frames48k);
                    RouteMixMatrix.MixRecordRoute(
                        wetSpan,
                        hasBacking ? backingSpan : ReadOnlySpan<float>.Empty,
                        hasBoard ? boardSpan : ReadOnlySpan<float>.Empty,
                        snap.Routing,
                        masterMute,
                        recMix);
                    rec.WriteFrames(recMix);
                }

                // Measure wet master output level & update decimated meter snapshot (~35-50 Hz internal, UI polls at 16 Hz)
                ComputePeakAndRmsDbfs(wetSpan, out var outPeakDb, out var outRmsDb, out var blockClips);
                if (blockClips > 0)
                {
                    Interlocked.Add(ref _clipCount, blockClips);
                }

                meterDecimator++;
                if (meterDecimator >= 4)
                {
                    meterDecimator = 0;
                    var underruns = captureRing.UnderrunCount
                        + (_monitorRing?.UnderrunCount ?? 0)
                        + (_cableRing?.UnderrunCount ?? 0);
                    var overruns = captureRing.OverrunCount
                        + (_monitorRing?.OverrunCount ?? 0)
                        + (_cableRing?.OverrunCount ?? 0);

                    var estLatencyMs = EstimatePipelineLatencyMs(canonicalBlockSize);
                    _currentMeter = new MeterSnapshot(
                        inPeakDb,
                        inRmsDb,
                        masterMute ? -120f : outPeakDb,
                        masterMute ? -120f : outRmsDb,
                        Interlocked.Read(ref _clipCount),
                        underruns,
                        overruns,
                        estLatencyMs);
                }
            }
        }
    }

    private double EstimatePipelineLatencyMs(int canonicalBlockSize)
    {
        var captureHwMs = _recorderHw?.LatencyMilliseconds > 0 ? _recorderHw.LatencyMilliseconds : 10.0;
        var dspAlgoMs = (_dspGraph.AlgorithmicLatencySamples / (double)CanonicalSampleRate) * 1000.0;
        var blockMs = (canonicalBlockSize / (double)CanonicalSampleRate) * 1000.0;

        var renderHwMs = 0.0;
        var ringQueueMs = 0.0;
        if (_monitorPlayer is not null && _monitorRing is not null && NegotiatedMonitorFormat is not null)
        {
            renderHwMs = _monitorPlayer.LatencyMilliseconds > 0 ? _monitorPlayer.LatencyMilliseconds : 15.0;
            ringQueueMs = (_monitorRing.AvailableToRead / (double)NegotiatedMonitorFormat.SampleRate) * 1000.0;
        }
        else if (_cablePlayer is not null && _cableRing is not null && NegotiatedCableFormat is not null)
        {
            renderHwMs = _cablePlayer.LatencyMilliseconds > 0 ? _cablePlayer.LatencyMilliseconds : 15.0;
            ringQueueMs = (_cableRing.AvailableToRead / (double)NegotiatedCableFormat.SampleRate) * 1000.0;
        }

        return Math.Round(captureHwMs + dspAlgoMs + blockMs + renderHwMs + ringQueueMs, 1);
    }

    private static void ComputePeakAndRmsDbfs(ReadOnlySpan<float> samples, out float peakDb, out float rmsDb, out int clipSamples)
    {
        clipSamples = 0;
        if (samples.IsEmpty)
        {
            peakDb = -120f;
            rmsDb = -120f;
            return;
        }

        var peak = 0f;
        var sumSq = 0.0;
        for (var i = 0; i < samples.Length; i++)
        {
            var a = MathF.Abs(samples[i]);
            if (!float.IsFinite(a))
            {
                continue;
            }

            if (a > peak)
            {
                peak = a;
            }

            if (a >= ClipThresholdLinear)
            {
                clipSamples++;
            }

            sumSq += a * a;
        }

        var rms = (float)Math.Sqrt(sumSq / samples.Length);
        peakDb = peak > 1e-6f ? 20f * MathF.Log10(peak) : -120f;
        rmsDb = rms > 1e-6f ? 20f * MathF.Log10(rms) : -120f;
    }

    private void OnCaptureRecordingStopped(object? sender, StoppedEventArgs e)
    {
        if (e.Exception is not null && State == EngineState.Live)
        {
            var (code, msg) = WasapiDeviceService.ClassifyAudioException(e.Exception);
            _ = HandleRuntimeDeviceFaultAsync(code, msg);
        }
    }

    private void OnRenderPlaybackStopped(object? sender, StoppedEventArgs e)
    {
        if (e.Exception is not null && State == EngineState.Live)
        {
            var (code, msg) = WasapiDeviceService.ClassifyAudioException(e.Exception);
            _ = HandleRuntimeDeviceFaultAsync(code, msg);
        }
    }

    private void OnSystemDeviceChanged(object? sender, DeviceChangeNotification e)
    {
        if (_disposed || State != EngineState.Live)
        {
            return;
        }

        var snap = _activeSettings;

        if (e.Kind == DeviceChangeKind.DefaultChanged)
        {
            // Retain explicit endpoint ID; NEVER auto-switch to speakers (docs/03_ARCHITECTURE.md & V-08)
            _defaultChangedWarning = "Thiết bị âm thanh mặc định của Windows vừa thay đổi. Voice Studio vẫn giữ nguyên thiết bị bạn đã chọn để tránh phát nhầm ra loa ngoài.";
            _logger?.Warn(_defaultChangedWarning);
            RuntimeWarning?.Invoke(this, _defaultChangedWarning);
            return;
        }

        if (e.Kind == DeviceChangeKind.Removed && !string.IsNullOrEmpty(e.EndpointId))
        {
            var matchesActive =
                string.Equals(e.EndpointId, snap.InputEndpointId, StringComparison.Ordinal) ||
                (snap.MonitorEnabled && string.Equals(e.EndpointId, snap.MonitorEndpointId, StringComparison.Ordinal)) ||
                (snap.VirtualRouteEnabled && string.Equals(e.EndpointId, snap.VirtualRenderEndpointId, StringComparison.Ordinal));

            if (matchesActive)
            {
                _ = HandleRuntimeDeviceFaultAsync(
                    AudioErrorCode.DeviceMissing,
                    "Thiết bị âm thanh đang sử dụng đã bị ngắt kết nối. Phiên Live đã tự động dừng an toàn.");
            }
        }
    }

    private async Task HandleRuntimeDeviceFaultAsync(AudioErrorCode code, string message)
    {
        if (_disposed)
        {
            return;
        }

        await _lifecycleGate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (State is EngineState.Off or EngineState.Error)
            {
                return;
            }

            _logger?.Error(message, code);
            _monitorWaveProvider?.SetMuted(true);
            _cableWaveProvider?.SetMuted(true);

            // Finalize any active recording cleanly so user loses zero audio on USB unplug
            var rec = _recorder;
            if (rec is not null && rec.State == RecordState.Recording)
            {
                try
                {
                    await rec.FinalizeAsync(CancellationToken.None).ConfigureAwait(false);
                }
                catch
                {
                    rec.AbortAndPreservePartial();
                }
            }

            await CleanupResourcesCoreAsync().ConfigureAwait(false);
            _currentMeter = MeterSnapshot.Silent;
            _stateMachine.Fail(code, message);
            RaiseStateChanged();
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    private async Task CleanupResourcesCoreAsync()
    {
        // 1. Mute outputs immediately before stopping streams
        _monitorWaveProvider?.SetMuted(true);
        _cableWaveProvider?.SetMuted(true);

        // 2. Unhook events & stop capture producer first
        if (_recorderHw is not null)
        {
            _recorderHw.DataAvailable -= OnCaptureDataAvailable;
            _recorderHw.RecordingStopped -= OnCaptureRecordingStopped;
            SafeGuard.TryHardwareStop(_recorderHw.StopRecording, _logger, "WasapiRecorder.Stop");
        }

        // 3. Cancel & join DSP worker thread
        await SafeGuard.TryCancelAsync(_workerCts).ConfigureAwait(false);

        _workSignal?.Set();
        if (_dspWorkerThread is not null && _dspWorkerThread.IsAlive)
        {
            _dspWorkerThread.Join(TimeSpan.FromSeconds(2));
        }
        _dspWorkerThread = null;

        SafeGuard.TryDispose(_workerCts, _logger, "WorkerCts");
        _workerCts = null;
        SafeGuard.TryDispose(_workSignal, _logger, "WorkSignal");
        _workSignal = null;

        // 4. Stop & dispose render consumers
        if (_monitorPlayer is not null)
        {
            _monitorPlayer.PlaybackStopped -= OnRenderPlaybackStopped;
            SafeGuard.TryHardwareStop(_monitorPlayer.Stop, _logger, "MonitorPlayer.Stop");
            SafeGuard.TryDispose(_monitorPlayer, _logger, "MonitorPlayer.Dispose");
            _monitorPlayer = null;
        }

        if (_cablePlayer is not null)
        {
            _cablePlayer.PlaybackStopped -= OnRenderPlaybackStopped;
            SafeGuard.TryHardwareStop(_cablePlayer.Stop, _logger, "CablePlayer.Stop");
            SafeGuard.TryDispose(_cablePlayer, _logger, "CablePlayer.Dispose");
            _cablePlayer = null;
        }

        if (_recorderHw is not null)
        {
            SafeGuard.TryDispose(_recorderHw, _logger, "WasapiRecorder.Dispose");
            _recorderHw = null;
        }

        _captureDevice?.Dispose();
        _captureDevice = null;
        _monitorDevice?.Dispose();
        _monitorDevice = null;
        _cableDevice?.Dispose();
        _cableDevice = null;

        // 5. Clear & release ring buffers
        _captureRing?.Clear();
        _captureRing = null;
        _monitorRing?.Clear();
        _monitorRing = null;
        _cableRing?.Clear();
        _cableRing = null;
        _monitorWaveProvider = null;
        _cableWaveProvider = null;
    }

    private void RaiseStateChanged() => StateChanged?.Invoke(this, EventArgs.Empty);

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _deviceService.DeviceChanged -= OnSystemDeviceChanged;
        CleanupResourcesCoreAsync().GetAwaiter().GetResult();
        _lifecycleGate.Dispose();
    }
}
