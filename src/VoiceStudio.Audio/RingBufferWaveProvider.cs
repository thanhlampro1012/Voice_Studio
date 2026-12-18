using NAudio.Wave;
using VoiceStudio.Core.Audio;
using VoiceStudio.Core.Contracts;

namespace VoiceStudio.Audio;

/// <summary>
/// Zero-allocation WASAPI render IWaveProvider backed by a dedicated SpscFloatRingBuffer.
/// Applies smoothed per-route volume, smooth MasterMute ramp, and -1 dBFS safety ceiling.
/// </summary>
public sealed class RingBufferWaveProvider : IWaveProvider
{
    public const float SafetyCeilingLinear = 0.891250938f; // -1 dBFS

    private readonly SpscFloatRingBuffer _ring;
    private readonly AudioFormatInfo _deviceFormat;
    private readonly float[] _monoScratch;
    private volatile float _targetVolume = 0.5f;
    private float _currentVolume = 0.5f;
    private volatile bool _muted;
    private float _muteGain = 1.0f;

    public RingBufferWaveProvider(WaveFormat waveFormat, SpscFloatRingBuffer ring, float initialVolume = 0.5f)
    {
        WaveFormat = waveFormat ?? throw new ArgumentNullException(nameof(waveFormat));
        _ring = ring ?? throw new ArgumentNullException(nameof(ring));
        _deviceFormat = WasapiFormatHelper.TryConvertWaveFormat(waveFormat)
            ?? throw new NotSupportedException($"Unsupported render WaveFormat: {waveFormat}");

        // Pre-allocate mono scratch large enough for up to 250 ms at device sample rate (zero callback allocation).
        var maxFrames = Math.Max(4096, _deviceFormat.SampleRate / 2);
        _monoScratch = new float[maxFrames];
        _targetVolume = Math.Clamp(initialVolume, 0f, 1f);
        _currentVolume = _targetVolume;
    }

    public WaveFormat WaveFormat { get; }

    public AudioFormatInfo DeviceFormat => _deviceFormat;

    public void SetVolume(double volume)
    {
        if (double.IsFinite(volume))
        {
            _targetVolume = (float)Math.Clamp(volume, 0.0, 1.0);
        }
    }

    public void SetMuted(bool muted)
    {
        _muted = muted;
    }

    public int Read(Span<byte> buffer)
    {
        if (buffer.IsEmpty)
        {
            return 0;
        }

        var frameBytes = PcmFormatConverter.BytesPerFrame(_deviceFormat);
        var totalFrames = buffer.Length / frameBytes;
        var bytesWrittenTotal = 0;
        var remainingFrames = totalFrames;

        var targetVol = _targetVolume;
        var targetMute = _muted ? 0.0f : 1.0f;
        // ~10 ms smoothing time constant
        var smoothCoeff = Math.Clamp(1.0f / Math.Max(32f, _deviceFormat.SampleRate * 0.01f), 0.0005f, 0.05f);

        while (remainingFrames > 0)
        {
            var chunkFrames = Math.Min(remainingFrames, _monoScratch.Length);
            var monoSpan = _monoScratch.AsSpan(0, chunkFrames);

            _ring.Read(monoSpan);

            for (var i = 0; i < chunkFrames; i++)
            {
                _currentVolume += (targetVol - _currentVolume) * smoothCoeff;
                _muteGain += (targetMute - _muteGain) * smoothCoeff;
                var s = monoSpan[i] * _currentVolume * _muteGain;
                monoSpan[i] = float.IsFinite(s)
                    ? Math.Clamp(s, -SafetyCeilingLinear, SafetyCeilingLinear)
                    : 0f;
            }

            var chunkByteSlice = buffer.Slice(bytesWrittenTotal, chunkFrames * frameBytes);
            var written = PcmFormatConverter.ConvertMonoFloatToDeviceBytes(monoSpan, _deviceFormat, chunkByteSlice, 1.0f);
            bytesWrittenTotal += written;
            remainingFrames -= chunkFrames;
        }

        // Zero any trailing non-frame-aligned bytes
        if (bytesWrittenTotal < buffer.Length)
        {
            buffer[bytesWrittenTotal..].Clear();
        }

        return buffer.Length;
    }
}
