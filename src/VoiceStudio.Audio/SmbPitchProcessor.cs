using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using VoiceStudio.Core.Interfaces;

namespace VoiceStudio.Audio;

/// <summary>
/// STFT Phase-Vocoder pitch processor wrapping NAudio's SmbPitchShiftingSampleProvider.
/// Used in M1 V17 spike benchmark comparison against WsolaPitchProcessor.
/// </summary>
public sealed class SmbPitchProcessor : IPitchProcessor
{
    private readonly PreallocatedInputProvider _source = new();
    private SmbPitchShiftingSampleProvider _shifter;
    private int _sampleRate = 48000;
    private readonly int _fftSize;
    private readonly long _osamp;

    public SmbPitchProcessor(int fftSize = 2048, long oversampling = 4)
    {
        _fftSize = fftSize;
        _osamp = oversampling;
        _shifter = new SmbPitchShiftingSampleProvider(_source, _fftSize, _osamp, 1.0f);
    }

    public int AlgorithmicLatencySamples => _shifter.LatencySamples;

    public void Configure(int sampleRate, double semitones)
    {
        var clampedRate = Math.Clamp(sampleRate, 8000, 192000);
        var clampedSt = double.IsFinite(semitones) ? Math.Clamp(semitones, -12.0, 12.0) : 0.0;
        var factor = (float)Math.Pow(2.0, clampedSt / 12.0);

        if (clampedRate != _sampleRate)
        {
            _sampleRate = clampedRate;
            _source.SetSampleRate(_sampleRate);
            _shifter = new SmbPitchShiftingSampleProvider(_source, _fftSize, _osamp, factor);
        }
        else
        {
            _shifter.PitchFactor = factor;
        }
    }

    public void Process(ReadOnlySpan<float> input, Span<float> output)
    {
        var count = Math.Min(input.Length, output.Length);
        _source.Load(input[..count]);
        _shifter.Read(output[..count]);
    }

    public void Reset()
    {
        var factor = _shifter.PitchFactor;
        _shifter = new SmbPitchShiftingSampleProvider(_source, _fftSize, _osamp, factor);
    }

    public void Dispose()
    {
    }

    private sealed class PreallocatedInputProvider : ISampleProvider
    {
        private float[] _staging = new float[4096];
        private int _offset;
        private int _available;

        public WaveFormat WaveFormat { get; private set; } = WaveFormat.CreateIeeeFloatWaveFormat(48000, 1);

        public void SetSampleRate(int sampleRate)
        {
            WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, 1);
        }

        public void Load(ReadOnlySpan<float> samples)
        {
            if (samples.Length > _staging.Length)
            {
                _staging = new float[samples.Length];
            }

            for (var i = 0; i < samples.Length; i++)
            {
                var s = samples[i];
                _staging[i] = float.IsFinite(s) ? s : 0f;
            }

            _offset = 0;
            _available = samples.Length;
        }

        public int Read(Span<float> buffer)
        {
            var toCopy = Math.Min(buffer.Length, _available);
            if (toCopy > 0)
            {
                _staging.AsSpan(_offset, toCopy).CopyTo(buffer[..toCopy]);
                _offset += toCopy;
                _available -= toCopy;
            }

            if (toCopy < buffer.Length)
            {
                buffer[toCopy..].Clear();
            }

            return buffer.Length;
        }
    }
}
