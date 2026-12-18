using System.Threading;

namespace VoiceStudio.Core.Audio;

/// <summary>
/// Lock-free Single-Producer Single-Consumer (SPSC) bounded float ring buffer for real-time audio.
/// - Zero heap allocations after construction.
/// - Producer ONLY mutates _writePos; Consumer ONLY mutates _readPos.
/// - Bounded lag: consumer drops excess oldest samples with a 32-sample crossfade ramp on overrun.
/// - Safe underrun: outputs silence and applies a 32-sample fade-in on recovery to prevent clicks/bursts (V-15).
/// </summary>
public sealed class SpscFloatRingBuffer
{
    private const int RampSamples = 32;

    private readonly float[] _buffer;
    private readonly int _capacity;
    private readonly int _maxLagSamples;
    private readonly int _targetLagSamples;

    private long _writePos;
    private long _readPos;
    private long _underrunCount;
    private long _overrunCount;
    private bool _needsFadeIn = true;

    public SpscFloatRingBuffer(int capacitySamples, int? maxLagSamples = null, int? targetLagSamples = null)
    {
        if (capacitySamples < 256)
        {
            throw new ArgumentOutOfRangeException(nameof(capacitySamples), "Capacity must be at least 256 samples.");
        }

        _capacity = capacitySamples;
        _buffer = new float[_capacity];
        _maxLagSamples = Math.Clamp(maxLagSamples ?? (int)(_capacity * 0.85), 128, _capacity);
        _targetLagSamples = Math.Clamp(targetLagSamples ?? (_capacity / 2), 64, _maxLagSamples);
    }

    public int Capacity => _capacity;

    public int AvailableToRead
    {
        get
        {
            var w = Volatile.Read(ref _writePos);
            var r = Volatile.Read(ref _readPos);
            var avail = (int)(w - r);
            return Math.Clamp(avail, 0, _capacity);
        }
    }

    public int AvailableToWrite => _capacity - AvailableToRead;

    public double FillRatio => (double)AvailableToRead / _capacity;

    public long UnderrunCount => Interlocked.Read(ref _underrunCount);

    public long OverrunCount => Interlocked.Read(ref _overrunCount);

    /// <summary>
    /// Producer thread: writes samples without blocking or allocating.
    /// If full, drops excess incoming samples with a short tail fade and increments OverrunCount.
    /// </summary>
    public int Write(ReadOnlySpan<float> source)
    {
        if (source.IsEmpty)
        {
            return 0;
        }

        var w = Volatile.Read(ref _writePos);
        var r = Volatile.Read(ref _readPos);
        var used = (int)(w - r);
        var free = _capacity - used;

        if (free <= 0)
        {
            Interlocked.Increment(ref _overrunCount);
            return 0;
        }

        var toWrite = Math.Min(source.Length, free);
        var dropped = source.Length - toWrite;
        var writeIndex = (int)(w % _capacity);

        var firstPart = Math.Min(toWrite, _capacity - writeIndex);
        source[..firstPart].CopyTo(_buffer.AsSpan(writeIndex, firstPart));

        var secondPart = toWrite - firstPart;
        if (secondPart > 0)
        {
            source.Slice(firstPart, secondPart).CopyTo(_buffer.AsSpan(0, secondPart));
        }

        if (dropped > 0)
        {
            // Apply tiny fade-out on the last samples before drop boundary to avoid hard step.
            var fadeLen = Math.Min(RampSamples, toWrite);
            for (var i = 0; i < fadeLen; i++)
            {
                var pos = (int)((w + toWrite - fadeLen + i) % _capacity);
                var gain = 1.0f - ((i + 1) / (float)(fadeLen + 1));
                _buffer[pos] *= gain;
            }

            Interlocked.Increment(ref _overrunCount);
        }

        Volatile.Write(ref _writePos, w + toWrite);
        return toWrite;
    }

    /// <summary>
    /// Consumer thread: reads exact destination.Length samples without blocking or allocating.
    /// Pads with silence on underrun and trims excess lag with crossfade on overrun.
    /// </summary>
    public int Read(Span<float> destination)
    {
        if (destination.IsEmpty)
        {
            return 0;
        }

        var w = Volatile.Read(ref _writePos);
        var r = Volatile.Read(ref _readPos);
        var avail = (int)(w - r);

        // Consumer-side bounded lag enforcement with smooth crossfade splice.
        if (avail > _maxLagSamples && avail > destination.Length)
        {
            var targetAvail = Math.Max(_targetLagSamples, destination.Length);
            var dropCount = avail - targetAvail;
            if (dropCount > 0)
            {
                var oldStart = r;
                r += dropCount;
                avail -= dropCount;

                // Crossfade first RampSamples of kept data with tail of dropped data.
                var xfade = Math.Min(RampSamples, Math.Min(dropCount, avail));
                for (var i = 0; i < xfade; i++)
                {
                    var oldSample = _buffer[(int)((oldStart + i) % _capacity)];
                    var newIdx = (int)((r + i) % _capacity);
                    var alpha = (i + 1) / (float)(xfade + 1);
                    _buffer[newIdx] = oldSample * (1.0f - alpha) + _buffer[newIdx] * alpha;
                }

                Interlocked.Increment(ref _overrunCount);
            }
        }

        if (avail <= 0)
        {
            destination.Clear();
            _needsFadeIn = true;
            Interlocked.Increment(ref _underrunCount);
            return 0;
        }

        var toRead = Math.Min(destination.Length, avail);
        var readIndex = (int)(r % _capacity);

        var firstPart = Math.Min(toRead, _capacity - readIndex);
        _buffer.AsSpan(readIndex, firstPart).CopyTo(destination[..firstPart]);

        var secondPart = toRead - firstPart;
        if (secondPart > 0)
        {
            _buffer.AsSpan(0, secondPart).CopyTo(destination.Slice(firstPart, secondPart));
        }

        Volatile.Write(ref _readPos, r + toRead);

        if (_needsFadeIn)
        {
            var fadeLen = Math.Min(RampSamples, toRead);
            for (var i = 0; i < fadeLen; i++)
            {
                destination[i] *= (i + 1) / (float)fadeLen;
            }
            _needsFadeIn = false;
        }

        if (toRead < destination.Length)
        {
            // Partial underrun: fade out tail and zero-pad remainder.
            var fadeOutLen = Math.Min(RampSamples, toRead);
            for (var i = 0; i < fadeOutLen; i++)
            {
                var idx = toRead - fadeOutLen + i;
                destination[idx] *= 1.0f - ((i + 1) / (float)(fadeOutLen + 1));
            }

            destination[toRead..].Clear();
            _needsFadeIn = true;
            Interlocked.Increment(ref _underrunCount);
        }

        return toRead;
    }

    /// <summary>
    /// Resets buffer state when session is stopped (not concurrent with active callbacks).
    /// </summary>
    public void Clear()
    {
        Array.Clear(_buffer);
        Volatile.Write(ref _readPos, 0);
        Volatile.Write(ref _writePos, 0);
        _needsFadeIn = true;
    }
}
