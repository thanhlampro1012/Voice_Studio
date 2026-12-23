using VoiceStudio.Core.Contracts;
using VoiceStudio.Core.Interfaces;

namespace VoiceStudio.Dsp;

public enum SpecialVoiceMode
{
    None = 0,
    Robot = 1,
    Radio = 2
}

/// <summary>
/// Full Zero-Allocation Real-Time Voice DSP Chain (M2: V05, V06, V07).
/// Order per docs/03_ARCHITECTURE.md & docs/08_CONTRACTS.md:
/// Sanitize -> Input Gain (smoothed) -> 80 Hz HPF -> RMS Noise Gate
/// -> YIN Monophonic F0 Pitch Correction -> Manual Pitch Transpose (via single WSOLA pass)
/// -> Special Mode (Robot ring-mod / Radio band-pass) -> 3-Band EQ -> Vocal Compressor
/// -> Bounded Echo -> Short Reverb -> Click-free Dry/Wet Bypass Crossfade (latency-aligned!)
/// -> Smooth MasterMute -> -1 dBFS Brickwall Safety Limiter.
/// </summary>
public sealed class VoiceDspGraph : IDspGraph
{
    public const float LimiterCeilingLinear = 0.891250938f; // -1 dBFS fixed per docs/08_CONTRACTS.md
    private const int DryDelayBufferSize = 4096;
    private const int DryDelayMask = DryDelayBufferSize - 1;

    private readonly RmsNoiseGate _noiseGate = new();
    private readonly YinPitchCorrector _pitchCorrector = new();
    private readonly WsolaPitchProcessor _pitchShifter = new();
    private readonly VocalCompressor _compressor = new();
    private readonly VocalDeEsser _deEsser = new();
    private SmoothPeakLimiter _peakLimiter;
    private BoundedEchoEffect? _echo;
    private StudioShortReverb? _reverb;

    private readonly float[] _dryAlignmentRing = new float[DryDelayBufferSize];
    private int _dryWritePos;

    // Pre-allocated block work buffers (zero GC per Process call)
    private float[] _stageBufA = new float[4096];
    private float[] _stageBufB = new float[4096];

    private BiquadFilter _hpf80;
    private BiquadFilter _formantLowShelf;
    private BiquadFilter _formantHighShelf;
    private BiquadFilter _eqLow;
    private BiquadFilter _eqMid;
    private BiquadFilter _eqHigh;
    private BiquadFilter _radioHpf;
    private BiquadFilter _radioLpf;

    private OnePoleSmoother _inputGainSmoother;
    private OnePoleSmoother _wetMixSmoother;
    private float _muteGain = 1.0f;
    private float _muteRampStep = 1.0f / 480.0f; // exact 10 ms linear ramp @ 48 kHz

    private double _manualPitchSemitones;
    private bool _correctionEnabled;
    private SpecialVoiceMode _specialMode;
    private double _robotPhase;
    private bool _bypass;
    private bool _initialized;

    public int SampleRate { get; private set; } = 48000;
    public int Channels => 1;

    public bool Bypass
    {
        get => _bypass;
        set
        {
            _bypass = value;
            if (_initialized)
            {
                _wetMixSmoother.SetTarget(value ? 0f : 1f);
            }
        }
    }

    public int AlgorithmicLatencySamples =>
        (_correctionEnabled || Math.Abs(_manualPitchSemitones) > 1e-4)
            ? _pitchShifter.AlgorithmicLatencySamples
            : _pitchShifter.AlgorithmicLatencySamples; // Constant 844-sample alignment prevents bypass clicks!

    public PitchTelemetry LatestPitchTelemetry =>
        _bypass ? PitchTelemetry.Inactive : _pitchCorrector.LatestTelemetry;

    public void Configure(
        int sampleRate,
        VoiceSettings settings,
        string presetId = "factory-clean",
        QualityMode quality = QualityMode.Balanced)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var rateChanged = !_initialized || sampleRate != SampleRate;
        SampleRate = Math.Clamp(sampleRate, 8000, 192000);
        var safeQuality = quality == QualityMode.Safe;

        var gainDb = double.IsFinite(settings.InputGainDb) ? Math.Clamp(settings.InputGainDb, -24.0, 12.0) : 0.0;
        var gainLinear = (float)Math.Pow(10.0, gainDb / 20.0);

        if (!_initialized)
        {
            _inputGainSmoother.Initialize(gainLinear, SampleRate, 20f);
            _wetMixSmoother.Initialize(_bypass ? 0f : 1f, SampleRate, 15f);
            _muteGain = 1.0f;
            _muteRampStep = 1.0f / Math.Max(32f, SampleRate * 0.010f);
            _initialized = true;
        }
        else
        {
            if (rateChanged)
            {
                _inputGainSmoother.SetTimeConstant(SampleRate, 20f);
                _wetMixSmoother.SetTimeConstant(SampleRate, 15f);
                _muteRampStep = 1.0f / Math.Max(32f, SampleRate * 0.010f);
            }
            _inputGainSmoother.SetTarget(gainLinear);
            _wetMixSmoother.SetTarget(_bypass ? 0f : 1f);
        }

        _hpf80.SetHighPass(SampleRate, 80.0, 0.7071);
        _noiseGate.Configure(SampleRate, settings.GateEnabled, settings.GateThresholdDb);

        _manualPitchSemitones = double.IsFinite(settings.PitchSemitones)
            ? Math.Clamp(settings.PitchSemitones, -12.0, 12.0)
            : 0.0;

        var corr = settings.Correction ?? new PitchCorrectionSettings();
        _correctionEnabled = corr.Enabled || corr.TrackOnly;
        _pitchCorrector.Configure(SampleRate, corr, safeQuality);
        _pitchShifter.Configure(SampleRate, _manualPitchSemitones + _pitchCorrector.CurrentCorrectionSemitones);

        _specialMode = ResolveSpecialMode(settings.CharacterMode, presetId);
        _radioHpf.SetHighPass(SampleRate, 320.0, 0.8);
        _radioLpf.SetLowPass(SampleRate, 3200.0, 0.8);

        // Zero-latency Anti-Chipmunk Formant & Timbre Tilt Compensator (0.0 ms latency, 0 B alloc)
        var userTiltDb = double.IsFinite(settings.TimbreTiltDb) ? Math.Clamp(settings.TimbreTiltDb, -6.0, 6.0) : 0.0;
        var autoFormantTiltDb = settings.AutoFormantKeep
            ? Math.Clamp(-_manualPitchSemitones * 0.45, -4.5, 4.5)
            : 0.0;
        var netTiltDb = Math.Clamp(userTiltDb + autoFormantTiltDb, -8.5, 8.5);
        if (Math.Abs(netTiltDb) < 0.02)
        {
            _formantLowShelf.SetBypass();
            _formantHighShelf.SetBypass();
        }
        else
        {
            _formantLowShelf.SetLowShelf(SampleRate, 350.0, -netTiltDb * 0.85);
            _formantHighShelf.SetHighShelf(SampleRate, 2500.0, netTiltDb);
        }

        _eqLow.SetLowShelf(SampleRate, 140.0, settings.EqLowDb);
        _eqMid.SetPeakingEq(SampleRate, 1200.0, 0.85, settings.EqMidDb);
        _eqHigh.SetHighShelf(SampleRate, 4200.0, settings.EqHighDb);

        _compressor.Configure(SampleRate, settings.CompressorThresholdDb, settings.CompressorRatio);
        _deEsser.Configure(SampleRate, settings.DeEsserEnabled);
        _peakLimiter.Configure(SampleRate);

        if (settings.EchoWet > 1e-4 || _echo is not null)
        {
            _echo ??= new BoundedEchoEffect();
            _echo.Configure(SampleRate, settings.EchoDelayMs, settings.EchoFeedback, settings.EchoWet);
        }

        if (settings.ReverbWet > 1e-4 || _reverb is not null)
        {
            _reverb ??= new StudioShortReverb();
            _reverb.Configure(SampleRate, settings.ReverbWet, safeQuality);
        }
    }

    public void Process(ReadOnlySpan<float> input, Span<float> output, bool masterMute)
    {
        var count = Math.Min(input.Length, output.Length);
        if (count <= 0)
        {
            return;
        }

        if (!_initialized)
        {
            Configure(SampleRate, new VoiceSettings());
        }

        EnsureScratchCapacity(count);
        var prePitch = _stageBufA.AsSpan(0, count);
        var wet = _stageBufB.AsSpan(0, count);

        if (masterMute && _muteGain <= 0f)
        {
            output[..count].Clear();
            return;
        }

        // Stage 1: Sanitize + Smoothed Input Gain + 80 Hz High-Pass + Noise Gate
        for (var i = 0; i < count; i++)
        {
            var raw = input[i];
            var clean = float.IsFinite(raw) ? raw : 0f;

            // Store clean dry sample in latency-compensating delay ring so A/B Bypass aligns in time with WSOLA!
            _dryAlignmentRing[(_dryWritePos + i) & DryDelayMask] = clean;

            var gained = clean * _inputGainSmoother.Next();
            var hpf = _hpf80.Process(gained);
            prePitch[i] = _noiseGate.Process(hpf);
        }

        // Stage 2: Monophonic F0 Correction (if enabled) -> Combined WSOLA Pitch Shifter (Correction + Manual Transpose)
        var corrSt = _correctionEnabled ? _pitchCorrector.AnalyzeBlock(prePitch) : 0f;
        _pitchShifter.Configure(SampleRate, _manualPitchSemitones + corrSt);
        _pitchShifter.Process(prePitch, wet);

        // Stage 3: Special Voice Mode (Robot ring modulation / Radio walkie-talkie band-pass) + 3-Band EQ + Compressor
        var robotStep = (2.0 * Math.PI * 58.0) / SampleRate;
        for (var i = 0; i < count; i++)
        {
            var s = wet[i];
            s = _formantLowShelf.Process(s);
            s = _formantHighShelf.Process(s);

            if (_specialMode == SpecialVoiceMode.Robot)
            {
                // Dual-harmonic ring modulation with wet = 0.48 (<= 0.5 per docs/08_CONTRACTS.md)
                var mod = (float)(Math.Sin(_robotPhase) + (0.35 * Math.Sin(_robotPhase * 2.0))) * 0.85f;
                _robotPhase += robotStep;
                if (_robotPhase >= 2.0 * Math.PI) _robotPhase -= 2.0 * Math.PI;
                s = (s * 0.52f) + ((s * mod) * 0.48f);
            }
            else if (_specialMode == SpecialVoiceMode.Radio)
            {
                s = _radioHpf.Process(s);
                s = _radioLpf.Process(s);
                s = MathF.Tanh(s * 1.65f) * 0.88f;
            }

            s = _eqLow.Process(s);
            s = _eqMid.Process(s);
            s = _eqHigh.Process(s);
            s = _deEsser.Process(s);
            s = _compressor.Process(s);

            wet[i] = float.IsFinite(s) ? s : 0f;
        }

        // Stage 4: Bounded Echo + Short Vocal Reverb
        _echo?.ProcessInPlace(wet);
        _reverb?.ProcessInPlace(wet);

        // Stage 5: Latency-aligned Dry/Wet Bypass Crossfade + Exact 10 ms Linear MasterMute + Brickwall -1 dBFS Safety Limiter
        var delayOffset = _pitchShifter.AlgorithmicLatencySamples;
        for (var i = 0; i < count; i++)
        {
            var wetMix = _wetMixSmoother.Next();
            _muteGain = masterMute
                ? MathF.Max(0f, _muteGain - _muteRampStep)
                : MathF.Min(1f, _muteGain + _muteRampStep);

            var alignedDryIdx = (_dryWritePos + i - delayOffset) & DryDelayMask;
            var dryAligned = _dryAlignmentRing[alignedDryIdx];

            var blended = ((dryAligned * (1.0f - wetMix)) + (wet[i] * wetMix)) * _muteGain;
            if (!float.IsFinite(blended))
            {
                output[i] = 0f;
                continue;
            }

            // Never bypass smooth safety limiter (-1 dBFS ceiling enforced on both Dry and Wet!)
            output[i] = _peakLimiter.Process(blended);
        }

        _dryWritePos = (_dryWritePos + count) & DryDelayMask;
    }

    public void Reset()
    {
        Array.Clear(_dryAlignmentRing);
        _dryWritePos = 0;
        _hpf80.ResetState();
        _formantLowShelf.ResetState();
        _formantHighShelf.ResetState();
        _eqLow.ResetState();
        _eqMid.ResetState();
        _eqHigh.ResetState();
        _radioHpf.ResetState();
        _radioLpf.ResetState();
        _noiseGate.Reset();
        _pitchCorrector.Reset();
        _pitchShifter.Reset();
        _compressor.Reset();
        _deEsser.Reset();
        _peakLimiter.Reset();
        _echo?.Reset();
        _reverb?.Reset();
        _robotPhase = 0.0;
    }

    public void Dispose()
    {
        _pitchShifter.Dispose();
    }

    private void EnsureScratchCapacity(int required)
    {
        if (required <= _stageBufA.Length)
        {
            return;
        }

        var newLen = Math.Max(required, _stageBufA.Length * 2);
        _stageBufA = new float[newLen];
        _stageBufB = new float[newLen];
    }

    public static SpecialVoiceMode ResolveSpecialMode(string? characterMode, string? presetId = null)
    {
        if (!string.IsNullOrWhiteSpace(characterMode))
        {
            if (string.Equals(characterMode, "robot", StringComparison.OrdinalIgnoreCase))
            {
                return SpecialVoiceMode.Robot;
            }
            if (string.Equals(characterMode, "radio", StringComparison.OrdinalIgnoreCase))
            {
                return SpecialVoiceMode.Radio;
            }
        }

        if (string.IsNullOrWhiteSpace(presetId))
        {
            return SpecialVoiceMode.None;
        }

        if (presetId.Contains("robot", StringComparison.OrdinalIgnoreCase))
        {
            return SpecialVoiceMode.Robot;
        }

        if (presetId.Contains("radio", StringComparison.OrdinalIgnoreCase))
        {
            return SpecialVoiceMode.Radio;
        }

        return SpecialVoiceMode.None;
    }
}
