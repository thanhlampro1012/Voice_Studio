namespace VoiceStudio.Dsp;

/// <summary>
/// Zero-allocation 1-pole exponential parameter smoother for click-free live slider & bypass transitions.
/// </summary>
public struct OnePoleSmoother
{
    private float _current;
    private float _target;
    private float _coeff;

    public float Current => _current;
    public float Target => _target;

    public void Initialize(float initialValue, int sampleRate, float smoothingTimeMs = 20f)
    {
        _current = initialValue;
        _target = initialValue;
        SetTimeConstant(sampleRate, smoothingTimeMs);
    }

    public void SetTimeConstant(int sampleRate, float smoothingTimeMs)
    {
        var samples = Math.Max(1f, sampleRate * (smoothingTimeMs / 1000f));
        _coeff = 1.0f - MathF.Exp(-1.0f / samples);
    }

    public void SetTarget(float target)
    {
        if (float.IsFinite(target))
        {
            _target = target;
        }
    }

    public void Snap(float value)
    {
        if (float.IsFinite(value))
        {
            _current = value;
            _target = value;
        }
    }

    public float Next()
    {
        _current += (_target - _current) * _coeff;
        return _current;
    }
}

/// <summary>
/// Stable Direct-Form II Transposed Biquad Filter (RBJ Audio EQ Cookbook) with denormal & non-finite protection.
/// </summary>
public struct BiquadFilter
{
    private double _b0, _b1, _b2, _a1, _a2;
    private double _z1, _z2;

    public void ResetState()
    {
        _z1 = 0.0;
        _z2 = 0.0;
    }

    public void SetBypass()
    {
        _b0 = 1.0;
        _b1 = _b2 = _a1 = _a2 = 0.0;
    }

    public float Process(float x)
    {
        if (!float.IsFinite(x))
        {
            x = 0f;
        }

        var y = (_b0 * x) + _z1;
        _z1 = (_b1 * x) - (_a1 * y) + _z2;
        _z2 = (_b2 * x) - (_a2 * y);

        if (!double.IsFinite(y) || !double.IsFinite(_z1) || !double.IsFinite(_z2))
        {
            _z1 = _z2 = 0.0;
            return 0f;
        }

        if (Math.Abs(_z1) < 1e-20) _z1 = 0.0;
        if (Math.Abs(_z2) < 1e-20) _z2 = 0.0;

        return (float)y;
    }

    public void SetHighPass(int sampleRate, double freqHz, double q = 0.70710678)
    {
        var w0 = 2.0 * Math.PI * ClampFreq(freqHz, sampleRate) / sampleRate;
        var cosW0 = Math.Cos(w0);
        var alpha = Math.Sin(w0) / (2.0 * Math.Max(0.1, q));

        var b0 = (1.0 + cosW0) * 0.5;
        var b1 = -(1.0 + cosW0);
        var b2 = (1.0 + cosW0) * 0.5;
        var a0 = 1.0 + alpha;
        var a1 = -2.0 * cosW0;
        var a2 = 1.0 - alpha;
        SetNormalized(b0, b1, b2, a0, a1, a2);
    }

    public void SetLowPass(int sampleRate, double freqHz, double q = 0.70710678)
    {
        var w0 = 2.0 * Math.PI * ClampFreq(freqHz, sampleRate) / sampleRate;
        var cosW0 = Math.Cos(w0);
        var alpha = Math.Sin(w0) / (2.0 * Math.Max(0.1, q));

        var b0 = (1.0 - cosW0) * 0.5;
        var b1 = 1.0 - cosW0;
        var b2 = (1.0 - cosW0) * 0.5;
        var a0 = 1.0 + alpha;
        var a1 = -2.0 * cosW0;
        var a2 = 1.0 - alpha;
        SetNormalized(b0, b1, b2, a0, a1, a2);
    }

    public void SetPeakingEq(int sampleRate, double freqHz, double q, double gainDb)
    {
        if (Math.Abs(gainDb) < 1e-3)
        {
            SetBypass();
            return;
        }

        var a = Math.Pow(10.0, Math.Clamp(gainDb, -15.0, 15.0) / 40.0);
        var w0 = 2.0 * Math.PI * ClampFreq(freqHz, sampleRate) / sampleRate;
        var cosW0 = Math.Cos(w0);
        var alpha = Math.Sin(w0) / (2.0 * Math.Max(0.15, q));

        var b0 = 1.0 + (alpha * a);
        var b1 = -2.0 * cosW0;
        var b2 = 1.0 - (alpha * a);
        var a0 = 1.0 + (alpha / a);
        var a1 = -2.0 * cosW0;
        var a2 = 1.0 - (alpha / a);
        SetNormalized(b0, b1, b2, a0, a1, a2);
    }

    public void SetLowShelf(int sampleRate, double freqHz, double gainDb)
    {
        if (Math.Abs(gainDb) < 1e-3)
        {
            SetBypass();
            return;
        }

        var a = Math.Pow(10.0, Math.Clamp(gainDb, -15.0, 15.0) / 40.0);
        var w0 = 2.0 * Math.PI * ClampFreq(freqHz, sampleRate) / sampleRate;
        var cosW0 = Math.Cos(w0);
        var sinW0 = Math.Sin(w0);
        var twoSqrtAAlpha = 2.0 * Math.Sqrt(a) * (sinW0 * 0.5 * Math.Sqrt(2.0));

        var b0 = a * ((a + 1.0) - ((a - 1.0) * cosW0) + twoSqrtAAlpha);
        var b1 = 2.0 * a * ((a - 1.0) - ((a + 1.0) * cosW0));
        var b2 = a * ((a + 1.0) - ((a - 1.0) * cosW0) - twoSqrtAAlpha);
        var a0 = (a + 1.0) + ((a - 1.0) * cosW0) + twoSqrtAAlpha;
        var a1 = -2.0 * ((a - 1.0) + ((a + 1.0) * cosW0));
        var a2 = (a + 1.0) + ((a - 1.0) * cosW0) - twoSqrtAAlpha;
        SetNormalized(b0, b1, b2, a0, a1, a2);
    }

    public void SetHighShelf(int sampleRate, double freqHz, double gainDb)
    {
        if (Math.Abs(gainDb) < 1e-3)
        {
            SetBypass();
            return;
        }

        var a = Math.Pow(10.0, Math.Clamp(gainDb, -15.0, 15.0) / 40.0);
        var w0 = 2.0 * Math.PI * ClampFreq(freqHz, sampleRate) / sampleRate;
        var cosW0 = Math.Cos(w0);
        var sinW0 = Math.Sin(w0);
        var twoSqrtAAlpha = 2.0 * Math.Sqrt(a) * (sinW0 * 0.5 * Math.Sqrt(2.0));

        var b0 = a * ((a + 1.0) + ((a - 1.0) * cosW0) + twoSqrtAAlpha);
        var b1 = -2.0 * a * ((a - 1.0) + ((a + 1.0) * cosW0));
        var b2 = a * ((a + 1.0) + ((a - 1.0) * cosW0) - twoSqrtAAlpha);
        var a0 = (a + 1.0) - ((a - 1.0) * cosW0) + twoSqrtAAlpha;
        var a1 = 2.0 * ((a - 1.0) - ((a + 1.0) * cosW0));
        var a2 = (a + 1.0) - ((a - 1.0) * cosW0) - twoSqrtAAlpha;
        SetNormalized(b0, b1, b2, a0, a1, a2);
    }

    private void SetNormalized(double b0, double b1, double b2, double a0, double a1, double a2)
    {
        var invA0 = 1.0 / a0;
        _b0 = b0 * invA0;
        _b1 = b1 * invA0;
        _b2 = b2 * invA0;
        _a1 = a1 * invA0;
        _a2 = a2 * invA0;
    }

    private static double ClampFreq(double freqHz, int sampleRate) =>
        Math.Clamp(freqHz, 15.0, sampleRate * 0.45);
}

/// <summary>
/// Zero-allocation RMS Noise Gate with hysteresis, hold timer, and smooth attack/release envelope.
/// </summary>
public sealed class RmsNoiseGate
{
    private bool _enabled = true;
    private float _openThresholdSq;
    private float _closeThresholdSq;
    private float _rmsEnvCoeff;
    private float _attackCoeff;
    private float _releaseCoeff;
    private int _holdSamplesMax;

    private float _envSq;
    private float _gateGain = 1.0f;
    private bool _isOpen;
    private int _holdCounter;

    public void Configure(int sampleRate, bool enabled, double thresholdDb)
    {
        _enabled = enabled;
        var clampedDb = double.IsFinite(thresholdDb) ? Math.Clamp(thresholdDb, -80.0, -20.0) : -55.0;
        var openLin = (float)Math.Pow(10.0, clampedDb / 20.0);
        var closeLin = (float)Math.Pow(10.0, (clampedDb - 4.0) / 20.0); // 4 dB hysteresis
        _openThresholdSq = openLin * openLin;
        _closeThresholdSq = closeLin * closeLin;

        _rmsEnvCoeff = 1.0f - MathF.Exp(-1.0f / Math.Max(1f, sampleRate * 0.010f));  // 10 ms RMS window
        _attackCoeff = 1.0f - MathF.Exp(-1.0f / Math.Max(1f, sampleRate * 0.003f));  // 3 ms attack
        _releaseCoeff = 1.0f - MathF.Exp(-1.0f / Math.Max(1f, sampleRate * 0.110f)); // 110 ms release
        _holdSamplesMax = (int)(sampleRate * 0.035f);                                 // 35 ms hold
    }

    public void Reset()
    {
        _envSq = 0f;
        _gateGain = _enabled ? 0f : 1f;
        _isOpen = false;
        _holdCounter = 0;
    }

    public float Process(float x)
    {
        if (!_enabled)
        {
            return x;
        }

        _envSq += ((x * x) - _envSq) * _rmsEnvCoeff;
        if (_envSq >= _openThresholdSq)
        {
            _isOpen = true;
            _holdCounter = _holdSamplesMax;
        }
        else if (_isOpen && _envSq < _closeThresholdSq)
        {
            if (_holdCounter > 0)
            {
                _holdCounter--;
            }
            else
            {
                _isOpen = false;
            }
        }

        var targetGain = _isOpen ? 1.0f : 0.0f;
        var coeff = targetGain > _gateGain ? _attackCoeff : _releaseCoeff;
        _gateGain += (targetGain - _gateGain) * coeff;
        return x * _gateGain;
    }
}

/// <summary>
/// Zero-allocation soft-knee vocal compressor.
/// </summary>
public sealed class VocalCompressor
{
    private float _thresholdDb = -18f;
    private float _ratio = 2f;
    private float _makeupLinear = 1f;
    private float _attackCoeff;
    private float _releaseCoeff;
    private float _envLinear;

    public void Configure(int sampleRate, double thresholdDb, double ratio)
    {
        _thresholdDb = (float)(double.IsFinite(thresholdDb) ? Math.Clamp(thresholdDb, -40.0, 0.0) : -18.0);
        _ratio = (float)(double.IsFinite(ratio) ? Math.Clamp(ratio, 1.0, 8.0) : 2.0);

        var autoMakeupDb = Math.Clamp(Math.Abs(_thresholdDb) * (1.0 - (1.0 / _ratio)) * 0.25, 0.0, 5.0);
        _makeupLinear = _ratio <= 1.01f ? 1.0f : (float)Math.Pow(10.0, autoMakeupDb / 20.0);

        _attackCoeff = 1.0f - MathF.Exp(-1.0f / Math.Max(1f, sampleRate * 0.008f));  // 8 ms
        _releaseCoeff = 1.0f - MathF.Exp(-1.0f / Math.Max(1f, sampleRate * 0.100f)); // 100 ms
    }

    public void Reset() => _envLinear = 0f;

    public float Process(float x)
    {
        if (_ratio <= 1.01f)
        {
            return x;
        }

        var abs = MathF.Abs(x);
        var coeff = abs > _envLinear ? _attackCoeff : _releaseCoeff;
        _envLinear += (abs - _envLinear) * coeff;

        if (_envLinear < 1e-6f)
        {
            return x * _makeupLinear;
        }

        var levelDb = 20.0f * MathF.Log10(_envLinear);
        const float kneeWidthDb = 4.0f;
        var overshoot = levelDb - _thresholdDb;
        float gainReductionDb;

        if (overshoot <= -kneeWidthDb * 0.5f)
        {
            gainReductionDb = 0f;
        }
        else if (overshoot >= kneeWidthDb * 0.5f)
        {
            gainReductionDb = overshoot * (1.0f - (1.0f / _ratio));
        }
        else
        {
            var kneePos = overshoot + (kneeWidthDb * 0.5f);
            gainReductionDb = ((1.0f - (1.0f / _ratio)) * kneePos * kneePos) / (2.0f * kneeWidthDb);
        }

        var gainLinear = MathF.Pow(10.0f, -gainReductionDb / 20.0f) * _makeupLinear;
        return x * gainLinear;
    }
}

/// <summary>
/// Bounded pre-allocated Echo delay line (50..500 ms, feedback 0..0.55, wet 0..0.5) with feedback damping.
/// </summary>
public sealed class BoundedEchoEffect
{
    private readonly float[] _delayLine = new float[98304]; // >= 500 ms up to 192 kHz
    private int _writeIdx;
    private float _targetDelaySamples = 7200f;
    private float _currentDelaySamples = 7200f;
    private float _feedback;
    private OnePoleSmoother _wetSmoother;
    private float _dampState;
    private float _tailEnergy;

    public void Configure(int sampleRate, double delayMs, double feedback, double wet)
    {
        var clampedMs = double.IsFinite(delayMs) ? Math.Clamp(delayMs, 50.0, 500.0) : 150.0;
        _targetDelaySamples = Math.Clamp((float)(sampleRate * (clampedMs / 1000.0)), 64f, _delayLine.Length - 8f);
        _feedback = (float)(double.IsFinite(feedback) ? Math.Clamp(feedback, 0.0, 0.55) : 0.2);

        if (_wetSmoother.Current == 0f && _wetSmoother.Target == 0f)
        {
            _wetSmoother.Initialize(0f, sampleRate, 20f);
            _currentDelaySamples = _targetDelaySamples;
        }
        else
        {
            _wetSmoother.SetTimeConstant(sampleRate, 20f);
        }

        _wetSmoother.SetTarget((float)(double.IsFinite(wet) ? Math.Clamp(wet, 0.0, 0.5) : 0.0));
    }

    public void Reset()
    {
        Array.Clear(_delayLine);
        _writeIdx = 0;
        _dampState = 0f;
        _tailEnergy = 0f;
        _currentDelaySamples = _targetDelaySamples;
    }

    public void ProcessInPlace(Span<float> buffer)
    {
        if (_wetSmoother.Target < 1e-4f && _wetSmoother.Current < 1e-4f && _tailEnergy < 1e-7f)
        {
            return;
        }

        var len = _delayLine.Length;
        for (var i = 0; i < buffer.Length; i++)
        {
            var wet = _wetSmoother.Next();
            _currentDelaySamples += (_targetDelaySamples - _currentDelaySamples) * 0.001f;

            var readPos = _writeIdx - _currentDelaySamples;
            while (readPos < 0f) readPos += len;

            var idx0 = (int)readPos;
            var frac = readPos - idx0;
            var idx1 = (idx0 + 1) % len;
            var delayed = _delayLine[idx0] + ((_delayLine[idx1] - _delayLine[idx0]) * frac);

            // One-pole ~3.2 kHz feedback damping prevents harsh high-frequency buildup
            _dampState += (delayed - _dampState) * 0.35f;
            var fbSample = buffer[i] + (_dampState * _feedback);
            if (!float.IsFinite(fbSample) || MathF.Abs(fbSample) < 1e-18f)
            {
                fbSample = 0f;
            }

            _delayLine[_writeIdx] = Math.Clamp(fbSample, -1.5f, 1.5f);
            _writeIdx = (_writeIdx + 1) % len;

            _tailEnergy = (_tailEnergy * 0.995f) + (MathF.Abs(delayed) * 0.005f);
            buffer[i] += delayed * wet;
        }
    }
}

/// <summary>
/// Pre-allocated zero-allocation short vocal reverb (4 parallel damped combs + 2 series all-pass diffusers).
/// Automatically scales down to 2 combs in Safe quality mode and sleeps when wet == 0.
/// </summary>
public sealed class StudioShortReverb
{
    private static readonly double[] CombTimesSec = [0.0297, 0.0371, 0.0411, 0.0437];
    private static readonly double[] AllPassTimesSec = [0.0050, 0.0017];

    private readonly float[][] _combs =
    [
        new float[16384],
        new float[16384],
        new float[16384],
        new float[16384]
    ];
    private readonly int[] _combLens = [1425, 1780, 1972, 2097];
    private readonly int[] _combIdx = new int[4];
    private readonly float[] _combFilterStore = new float[4];

    private readonly float[][] _allPasses =
    [
        new float[4096],
        new float[4096]
    ];
    private readonly int[] _apLens = [240, 82];
    private readonly int[] _apIdx = new int[2];

    private OnePoleSmoother _wetSmoother;
    private int _activeCombCount = 4;
    private float _tailEnergy;

    public void Configure(int sampleRate, double wet, bool safeQuality)
    {
        _activeCombCount = safeQuality ? 2 : 4;
        for (var c = 0; c < 4; c++)
        {
            var newLen = Math.Clamp((int)(sampleRate * CombTimesSec[c]), 128, _combs[c].Length - 4);
            if (newLen != _combLens[c])
            {
                _combLens[c] = newLen;
                _combIdx[c] %= newLen;
            }
        }

        for (var a = 0; a < 2; a++)
        {
            var newLen = Math.Clamp((int)(sampleRate * AllPassTimesSec[a]), 32, _allPasses[a].Length - 4);
            if (newLen != _apLens[a])
            {
                _apLens[a] = newLen;
                _apIdx[a] %= newLen;
            }
        }

        if (_wetSmoother.Current == 0f && _wetSmoother.Target == 0f)
        {
            _wetSmoother.Initialize(0f, sampleRate, 20f);
        }
        else
        {
            _wetSmoother.SetTimeConstant(sampleRate, 20f);
        }

        _wetSmoother.SetTarget((float)(double.IsFinite(wet) ? Math.Clamp(wet, 0.0, 0.5) : 0.0));
    }

    public void Reset()
    {
        for (var c = 0; c < 4; c++)
        {
            Array.Clear(_combs[c]);
            _combIdx[c] = 0;
            _combFilterStore[c] = 0f;
        }

        for (var a = 0; a < 2; a++)
        {
            Array.Clear(_allPasses[a]);
            _apIdx[a] = 0;
        }

        _tailEnergy = 0f;
    }

    public void ProcessInPlace(Span<float> buffer)
    {
        if (_wetSmoother.Target < 1e-4f && _wetSmoother.Current < 1e-4f && _tailEnergy < 1e-7f)
        {
            return;
        }

        const float roomFeedback = 0.74f;
        const float damp1 = 0.30f;
        const float damp2 = 1.0f - damp1;
        const float allPassFeedback = 0.5f;
        var normComb = _activeCombCount == 2 ? 0.36f : 0.22f;

        for (var i = 0; i < buffer.Length; i++)
        {
            var wet = _wetSmoother.Next();
            var input = buffer[i] * 0.25f;
            var sum = 0f;

            for (var c = 0; c < _activeCombCount; c++)
            {
                var buf = _combs[c];
                var idx = _combIdx[c];
                var output = buf[idx];

                var store = (output * damp2) + (_combFilterStore[c] * damp1);
                if (!float.IsFinite(store) || MathF.Abs(store) < 1e-18f) store = 0f;
                _combFilterStore[c] = store;

                buf[idx] = Math.Clamp(input + (store * roomFeedback), -1.5f, 1.5f);
                idx++;
                if (idx >= _combLens[c]) idx = 0;
                _combIdx[c] = idx;

                sum += output;
            }

            var rev = sum * normComb;

            for (var a = 0; a < 2; a++)
            {
                var apBuf = _allPasses[a];
                var idx = _apIdx[a];
                var bufOut = apBuf[idx];
                var nextIn = rev + (bufOut * allPassFeedback);
                if (!float.IsFinite(nextIn) || MathF.Abs(nextIn) < 1e-18f) nextIn = 0f;
                apBuf[idx] = Math.Clamp(nextIn, -1.5f, 1.5f);
                rev = bufOut - rev;

                idx++;
                if (idx >= _apLens[a]) idx = 0;
                _apIdx[a] = idx;
            }

            _tailEnergy = (_tailEnergy * 0.995f) + (MathF.Abs(rev) * 0.005f);
            buffer[i] = (buffer[i] * (1.0f - (wet * 0.35f))) + (rev * wet);
        }
    }
}

/// <summary>
/// Zero-allocation sidechain-driven Dynamic High-Shelf Vocal De-Esser (~4.8 kHz+ sibilance tamer for harsh microphones).
/// Uses dedicated 2nd-order HPF (4.8 kHz) / LPF (2.2 kHz) sidechain detectors and a phase-coherent 1st-order 3.2 kHz
/// dynamic high-shelf (|H(jw)| &lt;= 1 across 0..Nyquist, bit-transparent when g == 1) to attenuate harsh "s/sh/ch" up to ~6.5 dB.
/// </summary>
public sealed class VocalDeEsser
{
    private bool _enabled = true;
    private BiquadFilter _sibDetectorHp;
    private BiquadFilter _bodyDetectorLp;
    private float _shelfLpState;
    private float _shelfLpAlpha;
    private float _sibEnv;
    private float _bodyEnv;
    private float _smoothedGain = 1.0f;
    private float _attackCoeff;
    private float _releaseCoeff;

    public void Configure(int sampleRate, bool enabled)
    {
        _enabled = enabled;
        _sibDetectorHp.SetHighPass(sampleRate, 4800.0, 0.7071);
        _bodyDetectorLp.SetLowPass(sampleRate, 2200.0, 0.7071);
        _shelfLpAlpha = 1.0f - MathF.Exp(-2.0f * MathF.PI * 3200.0f / Math.Max(8000, sampleRate));
        _attackCoeff = 1.0f - MathF.Exp(-1.0f / Math.Max(1f, sampleRate * 0.0015f)); // 1.5 ms fast sibilant catch
        _releaseCoeff = 1.0f - MathF.Exp(-1.0f / Math.Max(1f, sampleRate * 0.035f)); // 35 ms smooth release
    }

    public void Reset()
    {
        _sibDetectorHp.ResetState();
        _bodyDetectorLp.ResetState();
        _shelfLpState = 0f;
        _sibEnv = 0f;
        _bodyEnv = 0f;
        _smoothedGain = 1.0f;
    }

    public float Process(float x)
    {
        if (!_enabled)
        {
            return x;
        }

        // Dedicated sidechain detectors avoid IIR subtraction phase-cancellation overshoot
        var sibSide = MathF.Abs(_sibDetectorHp.Process(x));
        var bodySide = MathF.Abs(_bodyDetectorLp.Process(x));

        _sibEnv += (sibSide - _sibEnv) * (sibSide > _sibEnv ? _attackCoeff : _releaseCoeff);
        _bodyEnv += (bodySide - _bodyEnv) * _releaseCoeff;

        // Engage only when >4.8 kHz sibilant energy exceeds -22 dBFS (0.08f) and outweighs <2.2 kHz vowel body
        const float threshold = 0.08f;
        var targetGain = 1.0f;
        var referenceFloor = MathF.Max(threshold, (_bodyEnv * 0.85f) + 1e-5f);
        if (_sibEnv > referenceFloor)
        {
            var excessRatio = _sibEnv / referenceFloor;
            targetGain = Math.Clamp(1.0f / MathF.Pow(excessRatio, 0.75f), 0.30f, 1.0f);
        }

        var gainCoeff = targetGain < _smoothedGain ? _attackCoeff : _releaseCoeff;
        _smoothedGain += (targetGain - _smoothedGain) * gainCoeff;

        // Phase-coherent 1st-order dynamic high-shelf: H(jw) = (1 + j*(w/wc)*g) / (1 + j*(w/wc))
        _shelfLpState += (x - _shelfLpState) * _shelfLpAlpha;
        var high = x - _shelfLpState;
        return _shelfLpState + (high * _smoothedGain);
    }
}

/// <summary>
/// Zero-allocation fast-attack envelope gain-riding peak limiter (-1.0 dBFS ceiling) preventing harsh hard-clip crackle.
/// </summary>
public struct SmoothPeakLimiter
{
    public const float BrickwallCeiling = 0.891250938f; // -1.00 dBFS
    private const float KneeThreshold = 0.84139514f;    // -1.50 dBFS soft-engagement threshold

    private float _envPeak;
    private float _releaseCoeff;

    public void Configure(int sampleRate)
    {
        _releaseCoeff = MathF.Exp(-1.0f / Math.Max(1f, sampleRate * 0.050f)); // 50 ms transparent release
    }

    public void Reset() => _envPeak = 0f;

    public float Process(float x)
    {
        if (!float.IsFinite(x))
        {
            return 0f;
        }

        var abs = MathF.Abs(x);
        // Instantaneous peak catch + smooth exponential release prevents distortion crackle on shouts
        _envPeak = abs > _envPeak ? abs : (_envPeak * _releaseCoeff + abs * (1.0f - _releaseCoeff));

        if (_envPeak > KneeThreshold)
        {
            var gain = KneeThreshold / Math.Max(KneeThreshold, _envPeak);
            // Blend gently toward BrickwallCeiling
            var targetMax = KneeThreshold + ((BrickwallCeiling - KneeThreshold) * MathF.Tanh((_envPeak - KneeThreshold) * 6.0f));
            gain = targetMax / _envPeak;
            x *= gain;
        }

        return Math.Clamp(x, -BrickwallCeiling, BrickwallCeiling);
    }
}
