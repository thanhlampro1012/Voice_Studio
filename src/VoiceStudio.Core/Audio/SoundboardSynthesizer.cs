using System.Buffers.Binary;
using VoiceStudio.Core.Audio;

namespace VoiceStudio.Core.Audio;

public sealed record SoundboardClipInfo(
    string Id,
    string DisplayNameVi,
    string DisplayNameEn,
    float[] Samples48kMono)
{
    public double DurationSeconds => Samples48kMono.Length / 48000.0;
}

/// <summary>
/// Deterministic first-party synthesizer for the 3 P0 Soundboard effects (chime, clap, beep).
/// Zero third-party copyrighted audio; 100% original mathematical synthesis at 48 kHz mono.
/// </summary>
public static class SoundboardSynthesizer
{
    public const int SampleRate = 48000;
    public const string ChimeId = "chime";
    public const string ClapId = "clap";
    public const string BeepId = "beep";

    public static IReadOnlyList<SoundboardClipInfo> CreateDefaultClips() =>
    [
        new(ChimeId, "Chuông sáng (Chime)", "Studio Chime", SynthesizeChime()),
        new(ClapId, "Vỗ tay (Clap)", "Synth Clap", SynthesizeClap()),
        new(BeepId, "Bíp hiệu (Beep)", "Broadcast Beep", SynthesizeBeep())
    ];

    public static float[] SynthesizeChime()
    {
        // 0.60 s warm bell arpeggio: C5 (523.25 Hz) -> G5 (783.99 Hz) -> E6 (1318.51 Hz)
        var total = (int)(SampleRate * 0.60);
        var buf = new float[total];
        (double freq, int startSample, double decayRate, float amp)[] notes =
        [
            (523.25, 0, 6.5, 0.34f),
            (783.99, (int)(SampleRate * 0.055), 7.5, 0.30f),
            (1318.51, (int)(SampleRate * 0.110), 8.5, 0.24f)
        ];

        foreach (var (freq, start, decay, amp) in notes)
        {
            for (var i = start; i < total; i++)
            {
                var t = (i - start) / (double)SampleRate;
                var attack = Math.Min(1.0, (i - start) / (SampleRate * 0.005));
                var env = attack * Math.Exp(-decay * t);
                var tone = Math.Sin(2.0 * Math.PI * freq * t) + (0.25 * Math.Sin(2.0 * Math.PI * freq * 2.0 * t) * Math.Exp(-12.0 * t));
                buf[i] += (float)(amp * env * tone);
            }
        }

        ApplyFadeTailAndClamp(buf, 0.78f);
        return buf;
    }

    public static float[] SynthesizeClap()
    {
        // 0.34 s classic multi-burst studio handclap (3 micro-transients at 0, 11, 22 ms + filtered decay tail)
        var total = (int)(SampleRate * 0.34);
        var buf = new float[total];
        var rng = new Random(20261209); // fixed deterministic seed

        double bpState1 = 0.0, bpState2 = 0.0;
        int[] burstStarts = [0, (int)(SampleRate * 0.011), (int)(SampleRate * 0.022), (int)(SampleRate * 0.033)];

        for (var i = 0; i < total; i++)
        {
            var white = (rng.NextDouble() * 2.0) - 1.0;
            // Simple resonant band-pass around ~1.35 kHz
            bpState1 += 0.18 * (white - bpState1 - (0.35 * bpState2));
            bpState2 += 0.18 * bpState1;
            var filtered = bpState1 * 1.9;

            var env = 0.0;
            for (var b = 0; b < 3; b++)
            {
                if (i >= burstStarts[b] && i < burstStarts[b + 1])
                {
                    var dt = (i - burstStarts[b]) / (double)SampleRate;
                    env = Math.Exp(-140.0 * dt);
                }
            }

            if (i >= burstStarts[3])
            {
                var dt = (i - burstStarts[3]) / (double)SampleRate;
                env = 0.75 * Math.Exp(-16.0 * dt);
            }

            buf[i] = (float)(filtered * env * 0.75);
        }

        ApplyFadeTailAndClamp(buf, 0.80f);
        return buf;
    }

    public static float[] SynthesizeBeep()
    {
        // 0.28 s clean 880 Hz broadcast tone with raised-cosine 8 ms attack & release
        var total = (int)(SampleRate * 0.28);
        var buf = new float[total];
        var rampSamples = (int)(SampleRate * 0.008);

        for (var i = 0; i < total; i++)
        {
            var env = 1.0f;
            if (i < rampSamples)
            {
                env = 0.5f * (1.0f - MathF.Cos(MathF.PI * i / rampSamples));
            }
            else if (i > total - rampSamples)
            {
                var rem = total - i;
                env = 0.5f * (1.0f - MathF.Cos(MathF.PI * rem / rampSamples));
            }

            buf[i] = 0.48f * env * MathF.Sin(2.0f * MathF.PI * 880.0f * i / SampleRate);
        }

        ApplyFadeTailAndClamp(buf, 0.75f);
        return buf;
    }

    public static byte[] EncodeMonoPcm16Wav(ReadOnlySpan<float> samples, int sampleRate = SampleRate)
    {
        var dataBytes = samples.Length * 2;
        var wav = new byte[44 + dataBytes];

        "RIFF"u8.CopyTo(wav.AsSpan(0, 4));
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(4, 4), 36 + dataBytes);
        "WAVE"u8.CopyTo(wav.AsSpan(8, 4));
        "fmt "u8.CopyTo(wav.AsSpan(12, 4));
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(16, 4), 16); // PCM fmt chunk size
        BinaryPrimitives.WriteInt16LittleEndian(wav.AsSpan(20, 2), 1);  // AudioFormat = 1 (PCM)
        BinaryPrimitives.WriteInt16LittleEndian(wav.AsSpan(22, 2), 1);  // Mono
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(24, 4), sampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(28, 4), sampleRate * 2); // ByteRate
        BinaryPrimitives.WriteInt16LittleEndian(wav.AsSpan(32, 2), 2);  // BlockAlign
        BinaryPrimitives.WriteInt16LittleEndian(wav.AsSpan(34, 2), 16); // BitsPerSample
        "data"u8.CopyTo(wav.AsSpan(36, 4));
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(40, 4), dataBytes);

        PcmFormatConverter.ConvertFloatToPcm16Bytes(samples, wav.AsSpan(44, dataBytes));
        return wav;
    }

    public static float[]? TryDecodeMonoPcm16Wav(ReadOnlySpan<byte> wavBytes)
    {
        if (wavBytes.Length < 44)
        {
            return null;
        }

        if (!wavBytes[..4].SequenceEqual("RIFF"u8) || !wavBytes.Slice(8, 4).SequenceEqual("WAVE"u8))
        {
            return null;
        }

        var formatTag = BinaryPrimitives.ReadInt16LittleEndian(wavBytes.Slice(20, 2));
        var channels = BinaryPrimitives.ReadInt16LittleEndian(wavBytes.Slice(22, 2));
        var bits = BinaryPrimitives.ReadInt16LittleEndian(wavBytes.Slice(34, 2));
        var dataBytes = BinaryPrimitives.ReadInt32LittleEndian(wavBytes.Slice(40, 4));

        if (formatTag != 1 || channels < 1 || bits != 16 || dataBytes <= 0)
        {
            return null;
        }

        var actualBytes = Math.Min(dataBytes, wavBytes.Length - 44);
        var frameCount = actualBytes / (channels * 2);
        var result = new float[frameCount];
        PcmFormatConverter.ConvertToMonoFloat(
            wavBytes.Slice(44, frameCount * channels * 2),
            new Contracts.AudioFormatInfo(SampleRate, channels, 16, IsIeeeFloat: false),
            result);
        return result;
    }

    private static void ApplyFadeTailAndClamp(Span<float> buf, float ceiling)
    {
        var fade = Math.Min(256, buf.Length / 4);
        for (var i = 0; i < fade; i++)
        {
            var idx = buf.Length - fade + i;
            buf[idx] *= 1.0f - ((i + 1) / (float)fade);
        }

        for (var i = 0; i < buf.Length; i++)
        {
            buf[i] = float.IsFinite(buf[i]) ? Math.Clamp(buf[i], -ceiling, ceiling) : 0f;
        }
    }
}
