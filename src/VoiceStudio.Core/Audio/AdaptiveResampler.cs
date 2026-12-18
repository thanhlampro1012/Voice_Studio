namespace VoiceStudio.Core.Audio;

/// <summary>
/// Zero-allocation streaming 4-point Hermite cubic resampler with adaptive clock-drift compensation (±0.5%).
/// Preserves exact fractional phase and history across block boundaries without clicks or pitch artifacts.
/// </summary>
public sealed class AdaptiveResampler
{
    public const double MaxDriftAdjustment = 0.005; // ±0.5% per docs/03_ARCHITECTURE.md

    private int _inputRate = 48000;
    private int _outputRate = 48000;
    private double _driftAdjust; // smoothed in [-0.005, +0.005]
    private double _driftIntegral;
    private double _phase;

    // 4-point history window: _h0 (x[-3]), _h1 (x[-2]), _h2 (x[-1]), _h3 (x[0])
    private float _h0;
    private float _h1;
    private float _h2;
    private float _h3;
    private bool _primed;

    public int InputSampleRate => _inputRate;
    public int OutputSampleRate => _outputRate;
    public double CurrentDriftAdjustment => _driftAdjust;

    public void Configure(int inputSampleRate, int outputSampleRate)
    {
        _inputRate = Math.Clamp(inputSampleRate, 8000, 192000);
        _outputRate = Math.Clamp(outputSampleRate, 8000, 192000);
    }

    public void Reset()
    {
        _phase = 0.0;
        _driftAdjust = 0.0;
        _driftIntegral = 0.0;
        _h0 = _h1 = _h2 = _h3 = 0f;
        _primed = false;
    }

    /// <summary>
    /// Updates adaptive drift ratio smoothly via a bounded PI controller based on consumer ring fill ratio.
    /// Positive adjustment consumes slightly faster (produces slightly fewer output samples) when ring fills up;
    /// negative adjustment produces slightly more interpolated samples when ring drains. Clamped strictly to ±0.5%.
    /// </summary>
    public void UpdateDriftFromFillRatio(double fillRatio, double targetFillRatio = 0.5)
    {
        if (!double.IsFinite(fillRatio))
        {
            return;
        }

        var error = fillRatio - targetFillRatio;
        _driftIntegral = Math.Clamp(_driftIntegral + (error * 0.00025), -MaxDriftAdjustment, MaxDriftAdjustment);
        var rawAdjust = Math.Clamp((error * 0.025) + _driftIntegral, -MaxDriftAdjustment, MaxDriftAdjustment);
        // Smooth adjustment to avoid audible FM/wow/flutter
        _driftAdjust = (_driftAdjust * 0.92) + (rawAdjust * 0.08);
    }

    public void SetManualDriftAdjustment(double adjustment)
    {
        _driftAdjust = double.IsFinite(adjustment)
            ? Math.Clamp(adjustment, -MaxDriftAdjustment, MaxDriftAdjustment)
            : 0.0;
    }

    public int EstimateMaxOutputSamples(int inputSamples)
    {
        if (inputSamples <= 0)
        {
            return 0;
        }

        var maxRatio = (_outputRate / (double)_inputRate) * (1.0 + MaxDriftAdjustment + 0.02);
        return (int)Math.Ceiling(inputSamples * maxRatio) + 8;
    }

    /// <summary>
    /// Resamples mono input block into destination span with zero heap allocations.
    /// Returns exact number of output samples written.
    /// </summary>
    public int Process(ReadOnlySpan<float> input, Span<float> output)
    {
        if (input.IsEmpty || output.IsEmpty)
        {
            return 0;
        }

        // Fast exact copy only when rates match AND drift compensation is essentially zero.
        if (_inputRate == _outputRate && Math.Abs(_driftAdjust) < 1e-7 && _phase < 1e-7)
        {
            var copyLen = Math.Min(input.Length, output.Length);
            input[..copyLen].CopyTo(output[..copyLen]);
            UpdateHistoryFromTail(input[..copyLen]);
            return copyLen;
        }

        var step = (_inputRate / (double)_outputRate) * (1.0 + _driftAdjust);
        if (step <= 0.0)
        {
            step = 1.0;
        }

        if (!_primed)
        {
            var first = float.IsFinite(input[0]) ? input[0] : 0f;
            _h0 = _h1 = _h2 = _h3 = first;
            _primed = true;
        }

        var inIdx = 0;
        var outCount = 0;

        // Advance initial history if _phase >= 1 from previous block
        while (_phase >= 1.0 && inIdx < input.Length)
        {
            PushSample(input[inIdx++]);
            _phase -= 1.0;
        }

        while (inIdx < input.Length && outCount < output.Length)
        {
            // Ensure current interpolation interval [_h1 .. _h2] has lookahead _h3 loaded when starting block
            while (_phase >= 1.0 && inIdx < input.Length)
            {
                PushSample(input[inIdx++]);
                _phase -= 1.0;
            }

            if (_phase >= 1.0)
            {
                break;
            }

            output[outCount++] = Hermite4((float)_phase, _h0, _h1, _h2, _h3);
            _phase += step;

            while (_phase >= 1.0 && inIdx < input.Length)
            {
                PushSample(input[inIdx++]);
                _phase -= 1.0;
            }
        }

        // Consume any remaining input samples if output buffer filled early (keep state consistent)
        while (inIdx < input.Length && _phase >= 1.0)
        {
            PushSample(input[inIdx++]);
            _phase -= 1.0;
        }

        return outCount;
    }

    private void PushSample(float s)
    {
        var clean = float.IsFinite(s) ? s : 0f;
        _h0 = _h1;
        _h1 = _h2;
        _h2 = _h3;
        _h3 = clean;
    }

    private void UpdateHistoryFromTail(ReadOnlySpan<float> block)
    {
        var start = Math.Max(0, block.Length - 4);
        for (var i = start; i < block.Length; i++)
        {
            PushSample(block[i]);
        }
        _primed = true;
    }

    private static float Hermite4(float frac, float xm1, float x0, float x1, float x2)
    {
        var c = (x1 - xm1) * 0.5f;
        var v = x0 - x1;
        var w = c + v;
        var a = w + v + (x2 - x0) * 0.5f;
        var bNeg = w + a;
        return ((((a * frac) - bNeg) * frac + c) * frac + x0);
    }
}
