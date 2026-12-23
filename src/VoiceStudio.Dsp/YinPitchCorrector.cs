using VoiceStudio.Core.Contracts;

namespace VoiceStudio.Dsp;

/// <summary>
/// Zero-allocation Monophonic YIN (CMNDF) Fundamental Frequency (F0) Estimator & Musical Scale Pitch Corrector.
/// Implements docs/08_CONTRACTS.md & V-12:
/// - Voiced range: 70–500 Hz with RMS & CMNDF confidence gating (bypasses unvoiced/noise cleanly).
/// - Scales: Chromatic, Major, Natural Minor across all 12 root keys.
/// - Correction shift bounded to ±2.0 semitones with configurable strength (0..1) and retuneMs (30..250 ms).
/// </summary>
public sealed class YinPitchCorrector
{
    private static readonly string[] NoteNames = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];
    private static readonly string[] MidiNoteLabels = BuildMidiNoteLabelCache();
    private static readonly int[] ChromaticIntervals = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11];
    private static readonly int[] MajorIntervals = [0, 2, 4, 5, 7, 9, 11];
    private static readonly int[] MinorIntervals = [0, 2, 3, 5, 7, 8, 10];

    private const int RingCapacity = 4096;
    private const int RingMask = RingCapacity - 1;
    private const int MaxLagCapacity = 3000;

    private readonly float[] _ring = new float[RingCapacity];
    private readonly float[] _diff = new float[MaxLagCapacity];
    private readonly float[] _cmndf = new float[MaxLagCapacity];

    private int _writePos;
    private int _samplesSinceHop;
    private int _sampleRate = 48000;
    private int _windowSamples = 768;
    private int _hopSamples = 480; // 10 ms @ 48 kHz
    private int _tauMin = 92;      // ~520 Hz @ 48 kHz
    private int _tauMax = 700;     // ~68.5 Hz @ 48 kHz
    private int _decimation = 1;

    private bool _enabled;
    private int _rootPitchClass; // 0 = C .. 11 = B
    private int[] _allowedIntervals = ChromaticIntervals;
    private float _strength = 0.5f;
    private float _hopRetuneCoeff = 0.3f;

    private float _targetShiftSt;
    private float _smoothedShiftSt;
    private int _lastTargetMidi = -1;

    // Primitive zero-alloc telemetry state (record allocated only lazily when UI polls LatestTelemetry at 16 Hz!)
    private volatile bool _telIsVoiced;
    private volatile float _telFreqHz;
    private volatile int _telTargetMidi;
    private volatile int _telNearestMidi;
    private volatile float _telCentsError;
    private volatile float _telAppliedShiftSt;

    public PitchTelemetry LatestTelemetry =>
        (_enabled && _telIsVoiced)
            ? new PitchTelemetry(
                _telFreqHz,
                _telTargetMidi,
                FormatMidiNoteName(_telNearestMidi),
                _telCentsError,
                _telAppliedShiftSt,
                IsVoiced: true)
            : PitchTelemetry.Inactive;

    public float CurrentCorrectionSemitones => _enabled ? _smoothedShiftSt : 0f;

    public void Configure(int sampleRate, PitchCorrectionSettings settings, bool safeQuality = false)
    {
        ArgumentNullException.ThrowIfNull(settings);

        _sampleRate = Math.Clamp(sampleRate, 8000, 192000);
        _enabled = settings.Enabled || settings.TrackOnly;
        _strength = (float)(double.IsFinite(settings.Strength) ? Math.Clamp(settings.Strength, 0.0, 1.0) : 0.5);
        if (!settings.Enabled)
        {
            _strength = 0f;
        }

        var retuneMs = double.IsFinite(settings.RetuneMs) ? Math.Clamp(settings.RetuneMs, 30.0, 250.0) : 100.0;
        _hopSamples = Math.Max(64, (int)(_sampleRate * 0.010)); // 10 ms analysis hop
        _windowSamples = Math.Clamp((int)(_sampleRate * 0.018), 128, 1536); // 18 ms correlation window
        _tauMin = Math.Max(8, (int)(_sampleRate / 520.0));
        _tauMax = Math.Clamp((int)(_sampleRate / 68.0), _tauMin + 8, MaxLagCapacity - 4);
        _decimation = safeQuality ? 2 : 1;

        var hopMs = (_hopSamples * 1000.0) / _sampleRate;
        // Time constant mapped so 30 ms settles within ~3-4 hops while 250 ms glides gently
        _hopRetuneCoeff = (float)(1.0 - Math.Exp(-hopMs / (retuneMs * 0.35)));

        _rootPitchClass = ParseKeyToPitchClass(settings.Key);
        _allowedIntervals = (settings.Scale ?? "chromatic").Trim().ToLowerInvariant() switch
        {
            "major" => MajorIntervals,
            "minor" => MinorIntervals,
            _ => ChromaticIntervals
        };

        if (!_enabled)
        {
            _targetShiftSt = 0f;
            _smoothedShiftSt = 0f;
            _telIsVoiced = false;
        }
    }

    public void Reset()
    {
        Array.Clear(_ring);
        _writePos = 0;
        _samplesSinceHop = 0;
        _targetShiftSt = 0f;
        _smoothedShiftSt = 0f;
        _lastTargetMidi = -1;
        _telIsVoiced = false;
    }

    /// <summary>
    /// Feeds a block of mono dry voice samples and updates CurrentCorrectionSemitones & LatestTelemetry with zero allocations.
    /// </summary>
    public float AnalyzeBlock(ReadOnlySpan<float> input)
    {
        if (!_enabled)
        {
            return 0f;
        }

        for (var i = 0; i < input.Length; i++)
        {
            var s = input[i];
            _ring[_writePos & RingMask] = float.IsFinite(s) ? s : 0f;
            _writePos++;
            _samplesSinceHop++;

            if (_samplesSinceHop >= _hopSamples)
            {
                _samplesSinceHop = 0;
                RunYinHop();
            }
        }

        return _smoothedShiftSt;
    }

    private void RunYinHop()
    {
        var totalRequired = _windowSamples + _tauMax + 2;
        if (_writePos < totalRequired)
        {
            return;
        }

        var frameStart = _writePos - totalRequired;

        // 1. Voiced RMS energy check
        var energy = 0f;
        for (var j = 0; j < _windowSamples; j += _decimation)
        {
            var v = _ring[(frameStart + j) & RingMask];
            energy += v * v;
        }

        var sampleCount = (_windowSamples + _decimation - 1) / _decimation;
        var rms = MathF.Sqrt(energy / Math.Max(1, sampleCount));
        if (rms < 0.008f)
        {
            DecayUnvoiced();
            return;
        }

        // 2. Difference function d(tau) and Cumulative Mean Normalized Difference d'(tau)
        _diff[0] = 0f;
        _cmndf[0] = 1f;
        var runningSum = 0.0;

        for (var tau = 1; tau <= _tauMax; tau++)
        {
            var sumSq = 0f;
            for (var j = 0; j < _windowSamples; j += _decimation)
            {
                var delta = _ring[(frameStart + j) & RingMask] - _ring[(frameStart + j + tau) & RingMask];
                sumSq += delta * delta;
            }

            _diff[tau] = sumSq;
            runningSum += sumSq;
            _cmndf[tau] = runningSum > 1e-12 ? (float)((sumSq * tau) / runningSum) : 1f;
        }

        // 3. Absolute threshold first-minimum search (prevents sub-harmonic octave drops)
        const float yinThreshold = 0.15f;
        const float maxAllowedAperiodicity = 0.22f;
        var chosenTau = -1;

        for (var tau = _tauMin; tau < _tauMax; tau++)
        {
            if (_cmndf[tau] < yinThreshold)
            {
                while (tau + 1 < _tauMax && _cmndf[tau + 1] < _cmndf[tau])
                {
                    tau++;
                }
                chosenTau = tau;
                break;
            }
        }

        if (chosenTau < 0)
        {
            var minVal = float.MaxValue;
            var minIdx = -1;
            for (var tau = _tauMin; tau <= _tauMax; tau++)
            {
                if (_cmndf[tau] < minVal)
                {
                    minVal = _cmndf[tau];
                    minIdx = tau;
                }
            }

            if (minIdx > 0 && minVal <= maxAllowedAperiodicity)
            {
                chosenTau = minIdx;
            }
        }

        if (chosenTau <= 0)
        {
            DecayUnvoiced();
            return;
        }

        // 4. Parabolic interpolation around chosenTau for sub-cent F0 precision
        var refinedTau = (double)chosenTau;
        if (chosenTau > 1 && chosenTau < _tauMax)
        {
            var y0 = (double)_diff[chosenTau - 1];
            var y1 = (double)_diff[chosenTau];
            var y2 = (double)_diff[chosenTau + 1];
            var denom = 2.0 * ((2.0 * y1) - y2 - y0);
            if (Math.Abs(denom) > 1e-12)
            {
                var shift = (y2 - y0) / denom;
                refinedTau += Math.Clamp(shift, -0.5, 0.5);
            }
        }

        var f0 = _sampleRate / refinedTau;
        if (f0 is < 70.0 or > 500.0)
        {
            DecayUnvoiced();
            return;
        }

        // 5. Quantize to nearest allowed scale MIDI note (with 8-cent hysteresis to prevent warble)
        var exactMidi = 69.0 + (12.0 * Math.Log2(f0 / 440.0));
        var targetMidi = FindNearestScaleMidi(exactMidi, _lastTargetMidi);
        _lastTargetMidi = targetMidi;

        var rawDeltaSt = targetMidi - exactMidi;
        var centsError = (float)(-rawDeltaSt * 100.0); // positive cents = sharp above target note

        if (_strength <= 1e-4f)
        {
            _targetShiftSt = 0f;
            _smoothedShiftSt = 0f;
        }
        else
        {
            // Bounded to ±2.0 semitones per docs/08_CONTRACTS.md
            _targetShiftSt = (float)Math.Clamp(rawDeltaSt * _strength, -2.0, 2.0);
            _smoothedShiftSt += (_targetShiftSt - _smoothedShiftSt) * _hopRetuneCoeff;
        }

        var nearestChromaticMidi = (int)Math.Round(exactMidi);
        _telFreqHz = (float)Math.Round(f0, 1);
        _telTargetMidi = targetMidi;
        _telNearestMidi = nearestChromaticMidi;
        _telCentsError = (float)Math.Round(centsError, 1);
        _telAppliedShiftSt = (float)Math.Round(_smoothedShiftSt, 2);
        _telIsVoiced = true;
    }

    private void DecayUnvoiced()
    {
        _targetShiftSt = 0f;
        _smoothedShiftSt *= 0.72f;
        if (MathF.Abs(_smoothedShiftSt) < 1e-3f)
        {
            _smoothedShiftSt = 0f;
        }

        _lastTargetMidi = -1;
        _telIsVoiced = false;
    }

    private int FindNearestScaleMidi(double exactMidi, int previousMidi)
    {
        var center = (int)Math.Round(exactMidi);
        var bestMidi = center;
        var bestDist = double.MaxValue;

        for (var candidate = center - 3; candidate <= center + 3; candidate++)
        {
            if (!IsMidiAllowedInScale(candidate))
            {
                continue;
            }

            var dist = Math.Abs(candidate - exactMidi);
            if (candidate == previousMidi)
            {
                dist -= 0.08; // 8-cent hysteresis stabilizes boundary notes
            }

            if (dist < bestDist)
            {
                bestDist = dist;
                bestMidi = candidate;
            }
        }

        return bestMidi;
    }

    private bool IsMidiAllowedInScale(int midiNote)
    {
        var rel = ((midiNote % 12) + 12 - _rootPitchClass) % 12;
        for (var i = 0; i < _allowedIntervals.Length; i++)
        {
            if (_allowedIntervals[i] == rel)
            {
                return true;
            }
        }
        return false;
    }

    public static int ParseKeyToPitchClass(string? key) => (key ?? "C").Trim().ToUpperInvariant() switch
    {
        "C" => 0,
        "C#" or "DB" => 1,
        "D" => 2,
        "D#" or "EB" => 3,
        "E" => 4,
        "F" => 5,
        "F#" or "GB" => 6,
        "G" => 7,
        "G#" or "AB" => 8,
        "A" => 9,
        "A#" or "BB" => 10,
        "B" => 11,
        _ => 0
    };

    public static string FormatMidiNoteName(int midiNote) =>
        (uint)midiNote < (uint)MidiNoteLabels.Length ? MidiNoteLabels[midiNote] : "--";

    private static string[] BuildMidiNoteLabelCache()
    {
        var table = new string[128];
        table[0] = "--";
        for (var m = 1; m < table.Length; m++)
        {
            var pc = ((m % 12) + 12) % 12;
            var octave = (m / 12) - 1;
            table[m] = $"{NoteNames[pc]}{octave}";
        }
        return table;
    }
}
