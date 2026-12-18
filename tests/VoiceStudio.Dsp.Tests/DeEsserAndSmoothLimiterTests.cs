using VoiceStudio.Core.Contracts;
using VoiceStudio.Dsp;
using Xunit;

namespace VoiceStudio.Dsp.Tests;

public sealed class DeEsserAndSmoothLimiterTests
{
    [Fact]
    public void VocalDeEsser_AttenuatesHarshSibilance_WhilePreservingWarmVowelBody_ZeroAlloc()
    {
        const int sampleRate = 48000;
        const int blockSize = 256;
        var deEsser = new VocalDeEsser();
        deEsser.Configure(sampleRate, enabled: true);

        // 1. High-frequency 6200 Hz loud sibilant burst (0.60 amplitude) -> must be attenuated >= 2.5 dB
        var sibilantIn = new float[sampleRate / 2]; // 500 ms
        var sibilantOut = new float[sibilantIn.Length];
        for (var i = 0; i < sibilantIn.Length; i++)
        {
            sibilantIn[i] = 0.60f * MathF.Sin(2f * MathF.PI * 6200f * i / sampleRate);
            sibilantOut[i] = deEsser.Process(sibilantIn[i]);
        }

        var sibDryRms = ComputeTailRms(sibilantIn);
        var sibWetRms = ComputeTailRms(sibilantOut);
        var sibReductionDb = 20.0 * Math.Log10(sibDryRms / Math.Max(1e-7, sibWetRms));
        Assert.True(sibReductionDb >= 2.5, $"Expected >= 2.5 dB sibilance reduction, got {sibReductionDb:F2} dB");

        // 2. Warm 320 Hz vocal fundamental (0.60 amplitude) -> body preserved within 0.4 dB
        deEsser.Reset();
        var vowelIn = new float[sampleRate / 2];
        var vowelOut = new float[vowelIn.Length];
        for (var i = 0; i < vowelIn.Length; i++)
        {
            vowelIn[i] = 0.60f * MathF.Sin(2f * MathF.PI * 320f * i / sampleRate);
            vowelOut[i] = deEsser.Process(vowelIn[i]);
        }

        var vowelDryRms = ComputeTailRms(vowelIn);
        var vowelWetRms = ComputeTailRms(vowelOut);
        var vowelDiffDb = Math.Abs(20.0 * Math.Log10(vowelDryRms / Math.Max(1e-7, vowelWetRms)));
        Assert.True(vowelDiffDb <= 0.4, $"Expected <= 0.4 dB vowel body shift, got {vowelDiffDb:F2} dB");

        // 3. Steady-state zero heap allocation check on DSP thread (warm helper first to settle JIT/OSR)
        var block = new float[blockSize];
        for (var i = 0; i < blockSize; i++)
        {
            block[i] = 0.5f * MathF.Sin(2f * MathF.PI * 5800f * i / sampleRate);
        }

        _ = RunDeEsserIterations(deEsser, block, blocks: 64);

        var beforeAlloc = GC.GetAllocatedBytesForCurrentThread();
        var acc = RunDeEsserIterations(deEsser, block, blocks: 500);
        var afterAlloc = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, afterAlloc - beforeAlloc);
        Assert.True(float.IsFinite(acc));
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static float RunDeEsserIterations(VocalDeEsser deEsser, float[] block, int blocks)
    {
        var acc = 0f;
        for (var b = 0; b < blocks; b++)
        {
            for (var i = 0; i < block.Length; i++)
            {
                acc += deEsser.Process(block[i]);
            }
        }
        return acc;
    }

    [Fact]
    public void VocalDeEsser_WhenDisabled_IsBitExactPassThrough()
    {
        var deEsser = new VocalDeEsser();
        deEsser.Configure(48000, enabled: false);

        for (var i = 0; i < 512; i++)
        {
            var x = 0.75f * MathF.Sin(2f * MathF.PI * 7000f * i / 48000f);
            Assert.Equal(x, deEsser.Process(x));
        }
    }

    [Fact]
    public void SmoothPeakLimiter_ClampsOverdrivenPlus12DbSignal_AtOrBelowMinus1Dbfs_WithoutNaN()
    {
        var limiter = new SmoothPeakLimiter();
        limiter.Configure(48000);

        // Sanitize non-finite samples to 0f without poisoning envelope state
        Assert.Equal(0f, limiter.Process(float.NaN));
        Assert.Equal(0f, limiter.Process(float.PositiveInfinity));
        Assert.Equal(0f, limiter.Process(float.NegativeInfinity));

        // Feed +12 dBFS (amplitude = 4.0f) 440 Hz sine wave
        var prev = 0f;
        var maxJump = 0f;
        for (var i = 0; i < 4800; i++)
        {
            var overdriven = 4.0f * MathF.Sin(2f * MathF.PI * 440f * i / 48000f);
            var y = limiter.Process(overdriven);
            Assert.True(float.IsFinite(y));
            Assert.InRange(y, -SmoothPeakLimiter.BrickwallCeiling - 1e-6f, SmoothPeakLimiter.BrickwallCeiling + 1e-6f);
            if (i > 0)
            {
                maxJump = MathF.Max(maxJump, MathF.Abs(y - prev));
            }
            prev = y;
        }

        // Smooth gain-riding envelope avoids full-scale discontinuities
        Assert.True(maxJump < 0.25f, $"Limiter produced abrupt discontinuity jump {maxJump:F3}");
    }

    [Fact]
    public void VoiceDspGraph_DeEsserToggle_ReducesSibilantOutputAndAllocatesZeroBytes()
    {
        const int sampleRate = 48000;
        const int frames = 12000; // 250 ms
        var compositeIn = new float[frames];
        for (var i = 0; i < frames; i++)
        {
            compositeIn[i] = (0.15f * MathF.Sin(2f * MathF.PI * 260f * i / sampleRate))
                           + (0.55f * MathF.Sin(2f * MathF.PI * 6400f * i / sampleRate));
        }

        var outWithDeEsser = RunGraphInBlocks(compositeIn, deEsserEnabled: true, out var allocOn);
        var outNoDeEsser = RunGraphInBlocks(compositeIn, deEsserEnabled: false, out var allocOff);

        Assert.Equal(0L, allocOn);
        Assert.Equal(0L, allocOff);

        var rmsOn = ComputeTailRms(outWithDeEsser);
        var rmsOff = ComputeTailRms(outNoDeEsser);
        Assert.True(rmsOn < rmsOff * 0.88, $"Expected De-Esser ON RMS ({rmsOn:F4}) < 0.88 * OFF RMS ({rmsOff:F4})");
    }

    [Fact]
    public void VoiceDspGraph_AutoFormantKeep_And_TimbreTiltDb_ShapeSpectrumWithZeroAllocations()
    {
        const int sampleRate = 48000;
        const int frames = 12288;
        var highBrightTone = new float[frames];
        var lowChestTone = new float[frames];
        for (var i = 0; i < frames; i++)
        {
            highBrightTone[i] = 0.35f * MathF.Sin(2f * MathF.PI * 3600f * i / sampleRate);
            lowChestTone[i] = 0.35f * MathF.Sin(2f * MathF.PI * 200f * i / sampleRate);
        }

        // 1. Pitching UP +5 st with AutoFormantKeep=true softens 3.6 kHz chipmunk brightness vs AutoFormantKeep=false
        var pitchedKeepOn = RunCustomVoiceInBlocks(
            highBrightTone,
            new VoiceSettings { PitchSemitones = 5.0, AutoFormantKeep = true, DeEsserEnabled = false, GateEnabled = false, CompressorRatio = 1.0 },
            out var allocKeepOn);
        var pitchedKeepOff = RunCustomVoiceInBlocks(
            highBrightTone,
            new VoiceSettings { PitchSemitones = 5.0, AutoFormantKeep = false, DeEsserEnabled = false, GateEnabled = false, CompressorRatio = 1.0 },
            out var allocKeepOff);

        Assert.Equal(0L, allocKeepOn);
        Assert.Equal(0L, allocKeepOff);
        Assert.True(ComputeTailRms(pitchedKeepOn) < ComputeTailRms(pitchedKeepOff) * 0.86);

        // 2. Manual TimbreTiltDb = -5 dB (Warm) boosts 200 Hz chest body vs +5 dB (Bright)
        var warmLow = RunCustomVoiceInBlocks(
            lowChestTone,
            new VoiceSettings { TimbreTiltDb = -5.0, AutoFormantKeep = false, DeEsserEnabled = false, GateEnabled = false, CompressorRatio = 1.0 },
            out var allocWarm);
        var brightLow = RunCustomVoiceInBlocks(
            lowChestTone,
            new VoiceSettings { TimbreTiltDb = 5.0, AutoFormantKeep = false, DeEsserEnabled = false, GateEnabled = false, CompressorRatio = 1.0 },
            out var allocBright);

        Assert.Equal(0L, allocWarm);
        Assert.Equal(0L, allocBright);
        Assert.True(ComputeTailRms(warmLow) > ComputeTailRms(brightLow) * 1.40);
    }

    private static float[] RunCustomVoiceInBlocks(float[] input, VoiceSettings voice, out long allocatedBytes)
    {
        using var graph = new VoiceDspGraph();
        graph.Configure(48000, voice);

        var output = new float[input.Length];
        const int block = 256;
        for (var w = 0; w < 4; w++)
        {
            graph.Process(input.AsSpan(0, block), output.AsSpan(0, block), masterMute: false);
        }
        graph.Reset();

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var offset = 0; offset + block <= input.Length; offset += block)
        {
            graph.Process(input.AsSpan(offset, block), output.AsSpan(offset, block), masterMute: false);
        }
        var after = GC.GetAllocatedBytesForCurrentThread();
        allocatedBytes = after - before;
        return output;
    }

    private static float[] RunGraphInBlocks(float[] input, bool deEsserEnabled, out long allocatedBytes)
    {
        using var graph = new VoiceDspGraph();
        var voice = new VoiceSettings
        {
            GateEnabled = false,
            DeEsserEnabled = deEsserEnabled,
            CompressorRatio = 1.0
        };
        graph.Configure(48000, voice);

        var output = new float[input.Length];
        const int block = 256;

        // Warmup 4 blocks
        for (var w = 0; w < 4; w++)
        {
            graph.Process(input.AsSpan(0, block), output.AsSpan(0, block), masterMute: false);
        }
        graph.Reset();

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var offset = 0; offset + block <= input.Length; offset += block)
        {
            graph.Process(input.AsSpan(offset, block), output.AsSpan(offset, block), masterMute: false);
        }
        var after = GC.GetAllocatedBytesForCurrentThread();
        allocatedBytes = after - before;
        return output;
    }

    private static double ComputeTailRms(ReadOnlySpan<float> samples)
    {
        var start = samples.Length / 4;
        var sumSq = 0.0;
        var count = 0;
        for (var i = start; i < samples.Length; i++)
        {
            sumSq += samples[i] * (double)samples[i];
            count++;
        }
        return Math.Sqrt(sumSq / Math.Max(1, count));
    }
}
