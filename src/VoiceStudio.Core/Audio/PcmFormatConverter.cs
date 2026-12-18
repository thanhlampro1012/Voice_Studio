using System.Buffers.Binary;
using System.Runtime.InteropServices;
using VoiceStudio.Core.Contracts;

namespace VoiceStudio.Core.Audio;

/// <summary>
/// Zero-allocation PCM / IEEE Float format & channel converter between hardware byte buffers and canonical mono float32.
/// Supports 16-bit PCM, 24-bit PCM, 32-bit PCM, 32-bit IEEE Float, mono/stereo/multi-channel.
/// </summary>
public static class PcmFormatConverter
{
    public static int BytesPerFrame(AudioFormatInfo format) =>
        Math.Max(1, format.Channels) * Math.Max(1, format.BitsPerSample / 8);

    /// <summary>
    /// Converts interleaved capture bytes into mono float32 [-1, 1] frames.
    /// Returns number of mono frames written.
    /// </summary>
    public static int ConvertToMonoFloat(
        ReadOnlySpan<byte> sourceBytes,
        AudioFormatInfo format,
        Span<float> monoDestination)
    {
        var channels = Math.Max(1, format.Channels);
        var bytesPerSample = format.BitsPerSample / 8;
        if (bytesPerSample is not (2 or 3 or 4))
        {
            monoDestination.Clear();
            return 0;
        }

        var frameBytes = channels * bytesPerSample;
        var availableFrames = sourceBytes.Length / frameBytes;
        var frames = Math.Min(availableFrames, monoDestination.Length);
        var mixChannels = Math.Min(channels, 2); // average L+R for stereo or multi-channel audio interfaces
        var invMix = 1.0f / mixChannels;

        for (var f = 0; f < frames; f++)
        {
            var frameOffset = f * frameBytes;
            var sum = 0f;

            for (var ch = 0; ch < mixChannels; ch++)
            {
                var sampleOffset = frameOffset + (ch * bytesPerSample);
                var s = ReadSampleAsFloat(sourceBytes.Slice(sampleOffset, bytesPerSample), format.BitsPerSample, format.IsIeeeFloat);
                sum += float.IsFinite(s) ? s : 0f;
            }

            monoDestination[f] = Math.Clamp(sum * invMix, -1.0f, 1.0f);
        }

        return frames;
    }

    /// <summary>
    /// Converts canonical mono float32 samples into target device interleaved byte buffer (mono, stereo, or multi-channel).
    /// Returns number of bytes written.
    /// </summary>
    public static int ConvertMonoFloatToDeviceBytes(
        ReadOnlySpan<float> monoSource,
        AudioFormatInfo targetFormat,
        Span<byte> byteDestination,
        float gain = 1.0f)
    {
        var channels = Math.Max(1, targetFormat.Channels);
        var bytesPerSample = targetFormat.BitsPerSample / 8;
        if (bytesPerSample is not (2 or 3 or 4))
        {
            byteDestination.Clear();
            return 0;
        }

        var frameBytes = channels * bytesPerSample;
        var maxFrames = byteDestination.Length / frameBytes;
        var frames = Math.Min(monoSource.Length, maxFrames);

        for (var f = 0; f < frames; f++)
        {
            var raw = monoSource[f];
            var sample = float.IsFinite(raw) ? Math.Clamp(raw * gain, -1.0f, 1.0f) : 0f;
            var frameOffset = f * frameBytes;

            for (var ch = 0; ch < channels; ch++)
            {
                // Output mono signal to Left & Right (channels 0 & 1); silence auxiliary channels > 1.
                var chSample = ch < 2 ? sample : 0f;
                WriteFloatSample(chSample, byteDestination.Slice(frameOffset + (ch * bytesPerSample), bytesPerSample), targetFormat.BitsPerSample, targetFormat.IsIeeeFloat);
            }
        }

        return frames * frameBytes;
    }

    /// <summary>
    /// Converts mono float32 samples into PCM16 little-endian bytes with hard clipping guard (for WAV recording).
    /// </summary>
    public static int ConvertFloatToPcm16Bytes(ReadOnlySpan<float> samples, Span<byte> destination)
    {
        var count = Math.Min(samples.Length, destination.Length / 2);
        for (var i = 0; i < count; i++)
        {
            var s = float.IsFinite(samples[i]) ? Math.Clamp(samples[i], -1.0f, 1.0f) : 0f;
            var pcm = (short)Math.Clamp((int)MathF.Round(s * 32767.0f), short.MinValue, short.MaxValue);
            BinaryPrimitives.WriteInt16LittleEndian(destination.Slice(i * 2, 2), pcm);
        }

        return count * 2;
    }

    private static float ReadSampleAsFloat(ReadOnlySpan<byte> bytes, int bitsPerSample, bool isIeeeFloat)
    {
        if (isIeeeFloat && bitsPerSample == 32)
        {
            return MemoryMarshal.Read<float>(bytes);
        }

        return bitsPerSample switch
        {
            16 => BinaryPrimitives.ReadInt16LittleEndian(bytes) / 32768.0f,
            24 => ReadInt24LittleEndian(bytes) / 8388608.0f,
            32 => BinaryPrimitives.ReadInt32LittleEndian(bytes) / 2147483648.0f,
            _ => 0f
        };
    }

    private static void WriteFloatSample(float sample, Span<byte> dest, int bitsPerSample, bool isIeeeFloat)
    {
        if (isIeeeFloat && bitsPerSample == 32)
        {
            MemoryMarshal.Write(dest, in sample);
            return;
        }

        switch (bitsPerSample)
        {
            case 16:
            {
                var v = (short)Math.Clamp((int)MathF.Round(sample * 32767.0f), short.MinValue, short.MaxValue);
                BinaryPrimitives.WriteInt16LittleEndian(dest, v);
                break;
            }
            case 24:
            {
                var v = Math.Clamp((int)MathF.Round(sample * 8388607.0f), -8388608, 8388607);
                dest[0] = (byte)(v & 0xFF);
                dest[1] = (byte)((v >> 8) & 0xFF);
                dest[2] = (byte)((v >> 16) & 0xFF);
                break;
            }
            case 32:
            {
                var v = (int)Math.Clamp((long)Math.Round(sample * 2147483647.0), int.MinValue, int.MaxValue);
                BinaryPrimitives.WriteInt32LittleEndian(dest, v);
                break;
            }
            default:
                dest.Clear();
                break;
        }
    }

    private static int ReadInt24LittleEndian(ReadOnlySpan<byte> bytes)
    {
        var v = bytes[0] | (bytes[1] << 8) | (bytes[2] << 16);
        if ((v & 0x800000) != 0)
        {
            v |= unchecked((int)0xFF000000);
        }
        return v;
    }
}
