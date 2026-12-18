namespace VoiceStudio.Dsp;

using VoiceStudio.Core.Interfaces;

/// <summary>
/// Zero-allocation Time-Domain WSOLA (Waveform Similarity Overlap-Add) Dual-Head Pitch Processor.
/// - Pre-allocates an 8192-sample circular delay buffer.
/// - Uses complementary sin^2 / cos^2 Hann windows (w0 + w1 == 1.0 everywhere) over a 1024-sample (~21.3 ms @ 48kHz) grain.
/// - Searches [-300, +300] samples via normalized waveform similarity at each half-grain reset so crossfading heads stay phase-locked down to ~80 Hz fundamental frequency.
/// - Algorithmic latency: 844 samples (~17.6 ms @ 48 kHz), suitable for low-latency live voice & singing correction.
/// </summary>
public sealed class WsolaPitchProcessor : IPitchProcessor
{
    private const int RingSize = 8192;
    private const int RingMask = RingSize - 1;
    private const int DefaultGrainLength = 1024;
    private const int SearchRadius = 300;
    private const int SafeMargin = 32;
    private const int BaseDelaySamples = (DefaultGrainLength / 2) + SearchRadius + SafeMargin; // 844 samples (~17.58 ms @ 48kHz)

    private readonly float[] _ring = new float[RingSize];
    private int _writePos;
    private int _sampleRate = 48000;
    private double _targetRatio = 1.0;
    private double _currentRatio = 1.0;

    private double _grainPhase; // [0.0, 1.0) for Head 0; Head 1 is (_grainPhase + 0.5) % 1.0
    private double _delay0 = BaseDelaySamples;
    private double _delay1 = BaseDelaySamples;
    private bool _head1HalfTriggered;

    public int AlgorithmicLatencySamples => BaseDelaySamples;

    public void Configure(int sampleRate, double semitones)
    {
        _sampleRate = Math.Clamp(sampleRate, 8000, 192000);
        // Allow ±14 st total when combining ±12 st manual transpose + ±2 st singing correction
        var clampedSt = double.IsFinite(semitones) ? Math.Clamp(semitones, -14.0, 14.0) : 0.0;
        _targetRatio = Math.Pow(2.0, clampedSt / 12.0);
    }

    public void Reset()
    {
        Array.Clear(_ring);
        _writePos = 0;
        _grainPhase = 0.0;
        _currentRatio = _targetRatio;
        _delay0 = BaseDelaySamples;
        _delay1 = BaseDelaySamples;
        _head1HalfTriggered = false;
    }

    public void Process(ReadOnlySpan<float> input, Span<float> output)
    {
        var count = Math.Min(input.Length, output.Length);
        const double invGrain = 1.0 / DefaultGrainLength;

        for (var i = 0; i < count; i++)
        {
            var s = input[i];
            _ring[_writePos & RingMask] = float.IsFinite(s) ? s : 0f;
            _writePos++;

            // Smooth ratio gently per sample to prevent zipper artifacts during singing retune
            _currentRatio += (_targetRatio - _currentRatio) * 0.004;
            var ratio = _currentRatio;

            // Exact neutral pitch fast-path (maintains identical constant delay so toggling pitch never clicks)
            if (Math.Abs(ratio - 1.0) < 1e-4)
            {
                _delay0 = BaseDelaySamples;
                _delay1 = BaseDelaySamples;
                output[i] = ReadCubic(_writePos - BaseDelaySamples);
                continue;
            }

            var p0 = _grainPhase;
            var p1 = p0 + 0.5;
            if (p1 >= 1.0)
            {
                p1 -= 1.0;
            }

            // Complementary Hann weights: sin^2(pi * p0) + sin^2(pi * p1) == 1.0
            var sin0 = MathF.Sin(MathF.PI * (float)p0);
            var w0 = sin0 * sin0;
            var w1 = 1.0f - w0;

            var y0 = ReadCubic(_writePos - _delay0);
            var y1 = ReadCubic(_writePos - _delay1);
            output[i] = (y0 * w0) + (y1 * w1);

            var delayStep = 1.0 - ratio;
            _delay0 = Math.Clamp(_delay0 + delayStep, 8.0, RingSize - 16.0);
            _delay1 = Math.Clamp(_delay1 + delayStep, 8.0, RingSize - 16.0);

            var nextPhase = p0 + invGrain;

            // Head 1 wraps at p0 crossing 0.5 (where p1 == 0.0 -> w1 == 0.0, Head 0 is at peak w0 == 1.0)
            if (!_head1HalfTriggered && nextPhase >= 0.5)
            {
                _head1HalfTriggered = true;
                _delay1 = FindPhaseAlignedDelay(_delay0, ratio);
            }

            // Head 0 wraps at p0 crossing 1.0 (where p0 == 0.0 -> w0 == 0.0, Head 1 is at peak w1 == 1.0)
            if (nextPhase >= 1.0)
            {
                nextPhase -= 1.0;
                _head1HalfTriggered = false;
                _delay0 = FindPhaseAlignedDelay(_delay1, ratio);
            }

            _grainPhase = nextPhase;
        }
    }

    private double FindPhaseAlignedDelay(double activeHeadDelay, double ratio)
    {
        // Center the new head's sweep around BaseDelaySamples over its full grain lifetime
        var sweepHalf = 0.5 * DefaultGrainLength * (ratio - 1.0);
        var nominalDelay = Math.Clamp(BaseDelaySamples + sweepHalf, SafeMargin + SearchRadius, RingSize - SearchRadius - 128);

        var activeCenter = _writePos - (int)Math.Round(activeHeadDelay);
        var candidateBase = _writePos - (int)Math.Round(nominalDelay);

        var bestOffset = 0;
        var bestScore = float.NegativeInfinity;

        // Check reference energy first; if silence, skip search and jump directly to nominalDelay
        var refEnergy = 0f;
        for (var k = 0; k < 64; k += 2)
        {
            var rVal = _ring[(activeCenter - k) & RingMask];
            refEnergy += rVal * rVal;
        }

        if (refEnergy < 1e-7f)
        {
            return nominalDelay;
        }

        // Coarse step of 2 samples across [-SearchRadius, +SearchRadius], then ±1 refinement
        for (var offset = -SearchRadius; offset <= SearchRadius; offset += 2)
        {
            var dot = 0f;
            var candEnergy = 1e-9f;
            var candCenter = candidateBase - offset;

            for (var k = 0; k < 64; k += 2)
            {
                var a = _ring[(activeCenter - k) & RingMask];
                var b = _ring[(candCenter - k) & RingMask];
                dot += a * b;
                candEnergy += b * b;
            }

            var normCorr = dot / MathF.Sqrt(refEnergy * candEnergy);
            if (normCorr > bestScore)
            {
                bestScore = normCorr;
                bestOffset = offset;
            }
        }

        // Fine 1-sample neighbors around bestOffset
        for (var fine = bestOffset - 1; fine <= bestOffset + 1; fine += 2)
        {
            if (fine < -SearchRadius || fine > SearchRadius)
            {
                continue;
            }

            var dot = 0f;
            var candEnergy = 1e-9f;
            var candCenter = candidateBase - fine;

            for (var k = 0; k < 64; k += 2)
            {
                var a = _ring[(activeCenter - k) & RingMask];
                var b = _ring[(candCenter - k) & RingMask];
                dot += a * b;
                candEnergy += b * b;
            }

            var normCorr = dot / MathF.Sqrt(refEnergy * candEnergy);
            if (normCorr > bestScore)
            {
                bestScore = normCorr;
                bestOffset = fine;
            }
        }

        return Math.Clamp(nominalDelay + bestOffset, 12.0, RingSize - 32.0);
    }

    private float ReadCubic(double exactReadPos)
    {
        var baseIdx = (int)Math.Floor(exactReadPos);
        var frac = (float)(exactReadPos - baseIdx);

        var xm1 = _ring[(baseIdx - 1) & RingMask];
        var x0 = _ring[baseIdx & RingMask];
        var x1 = _ring[(baseIdx + 1) & RingMask];
        var x2 = _ring[(baseIdx + 2) & RingMask];

        var c = (x1 - xm1) * 0.5f;
        var v = x0 - x1;
        var w = c + v;
        var a = w + v + (x2 - x0) * 0.5f;
        var bNeg = w + a;
        return ((((a * frac) - bNeg) * frac + c) * frac + x0);
    }

    public void Dispose()
    {
    }
}
