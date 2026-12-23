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
/// Deterministic first-party synthesizer for the built-in soundboard.
/// Zero third-party copyrighted audio; 100% original mathematical synthesis at 48 kHz mono.
/// </summary>
public static class SoundboardSynthesizer
{
    public const int SampleRate = 48000;
    public const string ChimeId = "chime";
    public const string ClapId = "clap";
    public const string BeepId = "beep";
    public const string CorrectId = "correct";
    public const string WrongId = "wrong";
    public const string RimshotId = "rimshot";
    public const string SlideId = "slide";
    public const string CricketId = "cricket";
    public const string SadHornId = "sadhorn";
    public const string CrowdId = "crowd";

    public static IReadOnlyList<SoundboardClipInfo> CreateDefaultClips() =>
    [
        new(CorrectId, "Đúng rồi", "Correct", SynthesizeCorrect()),
        new(WrongId, "Sai rồi", "Wrong", SynthesizeWrong()),
        new(RimshotId, "Ba đùm chát", "Ba dum tss", SynthesizeRimshot()),
        new(CrowdId, "Khán giả", "Applause", SynthesizeCrowd()),
        new(SadHornId, "Kèn xịt", "Sad horn", SynthesizeSadHorn()),
        new(CricketId, "Dế kêu", "Crickets", SynthesizeCricket()),
        new(SlideId, "Té ngã", "Slide whistle", SynthesizeSlide()),
        new(ChimeId, "Chuông", "Chime", SynthesizeChime()),
        new(ClapId, "Vỗ tay", "Clap", SynthesizeClap()),
        new(BeepId, "Bíp", "Beep", SynthesizeBeep())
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

    /// <summary>Hai nốt đi lên, kiểu chuông trả lời đúng.</summary>
    public static float[] SynthesizeCorrect()
    {
        var buf = new float[(int)(SampleRate * 0.85)];
        AddBell(buf, 0.00, 659.26, 0.34f, 7.0);
        AddBell(buf, 0.14, 1046.50, 0.40f, 5.0);
        ApplyFadeTailAndClamp(buf, 0.80f);
        return buf;
    }

    /// <summary>Hai tiếng rè thấp, kiểu bấm nhầm đáp án.</summary>
    public static float[] SynthesizeWrong()
    {
        var buf = new float[(int)(SampleRate * 0.78)];
        AddBuzz(buf, 0.00, 0.20, 155.56);
        AddBuzz(buf, 0.27, 0.48, 116.54);
        ApplyFadeTailAndClamp(buf, 0.78f);
        return buf;
    }

    /// <summary>Hai tiếng trống rồi một tiếng chũm choẹ, dành cho câu đùa nhạt.</summary>
    public static float[] SynthesizeRimshot()
    {
        var buf = new float[(int)(SampleRate * 1.35)];
        var rng = new Random(7041);
        AddDrum(buf, 0.00, 205.0, 150.0, rng);
        AddDrum(buf, 0.17, 150.0, 98.0, rng);

        var start = (int)(SampleRate * 0.40);
        var prev = 0.0;
        for (var i = start; i < buf.Length; i++)
        {
            var t = (i - start) / (double)SampleRate;
            var white = (rng.NextDouble() * 2.0) - 1.0;
            var high = white - prev;
            prev = white;
            var metal = Math.Sin(2.0 * Math.PI * 5333.0 * t) * Math.Sin(2.0 * Math.PI * 7919.0 * t);
            buf[i] += (float)(((high * 0.24) + (metal * 0.10)) * Math.Min(1.0, t / 0.002) * Math.Exp(-4.2 * t));
        }

        ApplyFadeTailAndClamp(buf, 0.82f);
        return buf;
    }

    /// <summary>Tiếng còi trượt xuống rồi rơi bịch.</summary>
    public static float[] SynthesizeSlide()
    {
        var buf = new float[(int)(SampleRate * 1.25)];
        var fall = (int)(SampleRate * 0.86);
        var phase = 0.0;
        for (var i = 0; i < fall; i++)
        {
            var p = i / (double)fall;
            var freq = 1500.0 * Math.Pow(260.0 / 1500.0, p * p);
            freq *= 1.0 + (0.012 * Math.Sin(2.0 * Math.PI * 7.0 * i / SampleRate));
            phase += 2.0 * Math.PI * freq / SampleRate;
            var env = Math.Min(1.0, p / 0.05) * Math.Min(1.0, (1.0 - p) / 0.04);
            buf[i] = (float)(env * 0.36 * (Math.Sin(phase) + (0.16 * Math.Sin(3.0 * phase))));
        }

        AddDrum(buf, 0.89, 120.0, 52.0, new Random(33));
        ApplyFadeTailAndClamp(buf, 0.80f);
        return buf;
    }

    /// <summary>Dế kêu trong khoảng lặng ngượng ngùng.</summary>
    public static float[] SynthesizeCricket()
    {
        var buf = new float[(int)(SampleRate * 2.2)];
        double[] calls = [0.05, 0.80, 1.52];
        foreach (var call in calls)
        {
            for (var chirp = 0; chirp < 4; chirp++)
            {
                var start = (int)(SampleRate * (call + (chirp * 0.082)));
                var len = (int)(SampleRate * 0.052);
                for (var i = 0; i < len && start + i < buf.Length; i++)
                {
                    var t = i / (double)SampleRate;
                    var env = Math.Sin(Math.PI * i / len);
                    var trill = 0.55 + (0.45 * Math.Sin(2.0 * Math.PI * 148.0 * t));
                    buf[start + i] += (float)(0.30 * env * trill * Math.Sin(2.0 * Math.PI * (4350.0 + (chirp * 45.0)) * t));
                }
            }
        }

        ApplyFadeTailAndClamp(buf, 0.60f);
        return buf;
    }

    /// <summary>Bốn nốt kèn đi xuống, nốt cuối rung dài.</summary>
    public static float[] SynthesizeSadHorn()
    {
        var buf = new float[(int)(SampleRate * 2.3)];
        (double Start, double Len, double Freq)[] notes = [(0.00, 0.36, 293.66), (0.38, 0.36, 277.18), (0.76, 0.36, 261.63), (1.14, 1.10, 246.94)];
        foreach (var (at, length, freq) in notes)
        {
            var start = (int)(SampleRate * at);
            var len = (int)(SampleRate * length);
            var phase = 0.0;
            var isLast = length > 0.5;
            for (var i = 0; i < len && start + i < buf.Length; i++)
            {
                var t = i / (double)SampleRate;
                var p = i / (double)len;
                var wobble = isLast ? 0.028 * Math.Sin(2.0 * Math.PI * 5.4 * t) * Math.Min(1.0, t / 0.25) : 0.0;
                var bend = isLast ? 1.0 - (0.05 * p) : 1.0;
                phase += 2.0 * Math.PI * freq * bend * (1.0 + wobble) / SampleRate;
                // "Oa oa": độ sáng của tiếng kèn mở ra rồi khép lại trong mỗi nốt
                var open = 0.30 + (0.70 * Math.Sin(Math.PI * Math.Min(1.0, p * 1.15)));
                var tone = 0.0;
                for (var h = 1; h <= 9; h++)
                {
                    tone += Math.Sin(phase * h) * Math.Pow(open, h - 1) / Math.Sqrt(h);
                }
                var env = Math.Min(1.0, t / 0.025) * Math.Min(1.0, (1.0 - p) / 0.14);
                buf[start + i] += (float)(0.17 * env * tone);
            }
        }

        ApplyFadeTailAndClamp(buf, 0.80f);
        return buf;
    }

    /// <summary>Cả phòng vỗ tay: vài trăm tiếng vỗ lệch nhau.</summary>
    public static float[] SynthesizeCrowd()
    {
        var buf = new float[(int)(SampleRate * 2.6)];
        var rng = new Random(20261223);
        for (var n = 0; n < 420; n++)
        {
            var at = 2.45 * Math.Pow(rng.NextDouble(), 0.9);
            var swell = Math.Min(1.0, (at + 0.08) / 0.30) * Math.Min(1.0, (2.55 - at) / 0.95);
            var start = (int)(SampleRate * at);
            var color = 0.10 + (rng.NextDouble() * 0.22);
            var amp = (0.10 + (rng.NextDouble() * 0.22)) * swell;
            var decay = 95.0 + (rng.NextDouble() * 90.0);
            double low = 0.0, band = 0.0;
            var len = (int)(SampleRate * 0.045);
            for (var i = 0; i < len && start + i < buf.Length; i++)
            {
                var white = (rng.NextDouble() * 2.0) - 1.0;
                low += color * band;
                band += color * (white - low - (0.7 * band));
                buf[start + i] += (float)(band * amp * Math.Exp(-decay * i / SampleRate));
            }
        }

        ApplyFadeTailAndClamp(buf, 0.80f);
        return buf;
    }

    private static void AddBell(float[] buf, double atSeconds, double freq, float amp, double decay)
    {
        var start = (int)(SampleRate * atSeconds);
        for (var i = start; i < buf.Length; i++)
        {
            var t = (i - start) / (double)SampleRate;
            var tone = Math.Sin(2.0 * Math.PI * freq * t) + (0.22 * Math.Sin(2.0 * Math.PI * freq * 3.0 * t) * Math.Exp(-14.0 * t));
            buf[i] += (float)(amp * Math.Min(1.0, t / 0.004) * Math.Exp(-decay * t) * tone);
        }
    }

    private static void AddBuzz(float[] buf, double atSeconds, double seconds, double freq)
    {
        var start = (int)(SampleRate * atSeconds);
        var len = (int)(SampleRate * seconds);
        for (var i = 0; i < len && start + i < buf.Length; i++)
        {
            var t = i / (double)SampleRate;
            var tone = 0.0;
            for (var h = 1; h <= 11; h += 2)
            {
                tone += Math.Sin(2.0 * Math.PI * freq * h * t) / h;
            }
            var env = Math.Min(1.0, t / 0.006) * Math.Min(1.0, (seconds - t) / 0.03);
            buf[start + i] += (float)(0.42 * env * tone);
        }
    }

    private static void AddDrum(float[] buf, double atSeconds, double fromHz, double toHz, Random rng)
    {
        var start = (int)(SampleRate * atSeconds);
        var len = (int)(SampleRate * 0.26);
        var phase = 0.0;
        for (var i = 0; i < len && start + i < buf.Length; i++)
        {
            var t = i / (double)SampleRate;
            var freq = toHz + ((fromHz - toHz) * Math.Exp(-22.0 * t));
            phase += 2.0 * Math.PI * freq / SampleRate;
            var snap = ((rng.NextDouble() * 2.0) - 1.0) * 0.30 * Math.Exp(-60.0 * t);
            buf[start + i] += (float)(((0.66 * Math.Sin(phase) * Math.Exp(-15.0 * t)) + snap) * Math.Min(1.0, t / 0.0015));
        }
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
