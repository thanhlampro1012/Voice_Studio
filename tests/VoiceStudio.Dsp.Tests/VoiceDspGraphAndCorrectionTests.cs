using VoiceStudio.Core.Contracts;
using VoiceStudio.Core.Presets;
using VoiceStudio.Dsp;
using Xunit;
using Xunit.Abstractions;

namespace VoiceStudio.Dsp.Tests;

public sealed class VoiceDspGraphAndCorrectionTests(ITestOutputHelper output)
{
    [Fact]
    public void VoiceDspGraph_EnforcesLimiterCeiling_SanitizesNonFinite_AndMutesToSilence()
    {
        const int sampleRate = 48000;
        using var graph = new VoiceDspGraph();

        var extreme = new VoiceSettings
        {
            InputGainDb = 12.0,
            PitchSemitones = 4.0,
            GateEnabled = true,
            GateThresholdDb = -60.0,
            EqLowDb = 12.0,
            EqMidDb = 12.0,
            EqHighDb = 12.0,
            CompressorThresholdDb = -30.0,
            CompressorRatio = 6.0,
            EchoDelayMs = 250.0,
            EchoFeedback = 0.55,
            EchoWet = 0.5,
            ReverbWet = 0.5,
            CharacterMode = "robot"
        };
        graph.Configure(sampleRate, extreme, FactoryPresets.RobotId, QualityMode.Balanced);

        var inBuf = new float[256];
        var outBuf = new float[256];

        // 1. Impulse + NaN + Inf + huge clipped values
        for (var block = 0; block < 40; block++)
        {
            for (var i = 0; i < 256; i++)
            {
                inBuf[i] = (block == 0 && i == 0) ? 5.0f
                    : (block == 1 && i == 3) ? float.NaN
                    : (block == 1 && i == 4) ? float.PositiveInfinity
                    : (block == 1 && i == 5) ? float.NegativeInfinity
                    : 1.8f * MathF.Sin(2f * MathF.PI * 300f * ((block * 256) + i) / sampleRate);
            }

            graph.Process(inBuf, outBuf, masterMute: false);

            for (var i = 0; i < 256; i++)
            {
                Assert.True(float.IsFinite(outBuf[i]), $"Non-finite sample at block {block}, index {i}");
                Assert.InRange(outBuf[i], -VoiceDspGraph.LimiterCeilingLinear - 1e-5f, VoiceDspGraph.LimiterCeilingLinear + 1e-5f);
            }
        }

        // 2. MasterMute ramps smoothly to exact 0.0f within ~20 ms (~4 blocks of 256 samples)
        for (var block = 0; block < 8; block++)
        {
            graph.Process(inBuf, outBuf, masterMute: true);
        }

        Assert.All(outBuf, s => Assert.Equal(0f, s));
    }

    [Fact]
    public void VoiceDspGraph_RapidPresetSwitchingAndBypass_RemainsStableAndBounded()
    {
        const int sampleRate = 48000;
        using var graph = new VoiceDspGraph();
        var presets = FactoryPresets.GetAll();

        var inBuf = new float[256];
        var outBuf = new float[256];
        var phase = 0.0;

        for (var block = 0; block < 120; block++)
        {
            var preset = presets[block % presets.Count];
            var quality = (block % 2 == 0) ? QualityMode.Balanced : QualityMode.Safe;
            graph.Bypass = (block % 5 == 0);
            graph.Configure(sampleRate, preset.Voice, preset.Id, quality);

            for (var i = 0; i < 256; i++)
            {
                inBuf[i] = 0.45f * MathF.Sin((float)phase);
                phase += 2.0 * Math.PI * 240.0 / sampleRate;
            }

            graph.Process(inBuf, outBuf, masterMute: false);

            for (var i = 0; i < 256; i++)
            {
                Assert.True(float.IsFinite(outBuf[i]));
                Assert.True(MathF.Abs(outBuf[i]) <= VoiceDspGraph.LimiterCeilingLinear + 1e-5f);
            }
        }
    }

    [Theory]
    [InlineData("A", "minor", 220.0, +30.0)] // A3 + 30 cents -> pulls back to 220.0 Hz (A3)
    [InlineData("C", "major", 261.6256, -30.0)] // C4 - 30 cents -> pulls up to 261.63 Hz (C4)
    public void SingingPitchCorrection_PullsDetunedSteadyTone_WithinFifteenCents(
        string key,
        string scale,
        double targetNoteHz,
        double detuneCents)
    {
        const int sampleRate = 48000;
        const int blockSize = 256;
        const int totalBlocks = 320; // ~1.7 seconds

        var inputHz = targetNoteHz * Math.Pow(2.0, detuneCents / 1200.0);

        using var graph = new VoiceDspGraph();
        var settings = new VoiceSettings
        {
            GateEnabled = false,
            CompressorRatio = 1.0,
            Correction = new PitchCorrectionSettings
            {
                Enabled = true,
                Key = key,
                Scale = scale,
                Strength = 1.0,
                RetuneMs = 35.0
            }
        };
        graph.Configure(sampleRate, settings, FactoryPresets.CleanId, QualityMode.Balanced);

        var totalSamples = totalBlocks * blockSize;
        var input = new float[totalSamples];
        var result = new float[totalSamples];

        for (var i = 0; i < totalSamples; i++)
        {
            input[i] = 0.35f * MathF.Sin((float)(2.0 * Math.PI * inputHz * i / sampleRate));
        }

        for (var b = 0; b < totalBlocks; b++)
        {
            var off = b * blockSize;
            graph.Process(input.AsSpan(off, blockSize), result.AsSpan(off, blockSize), masterMute: false);
        }

        Assert.True(graph.LatestPitchTelemetry.IsVoiced);

        // Measure post-settle output frequency via fine 0.2 Hz Goertzel scan
        var steadySlice = result.AsSpan(totalSamples - 32768, 32768);
        var measuredHz = PitchSpikeTests.FindDominantFrequencyHz(
            steadySlice,
            sampleRate,
            minHz: targetNoteHz * 0.90,
            maxHz: targetNoteHz * 1.10,
            stepHz: 0.2);

        var residualCents = 1200.0 * Math.Log2(measuredHz / targetNoteHz);
        output.WriteLine(
            $"[V-12 {key} {scale}] Input={inputHz:F2} Hz ({detuneCents:+0;-0}c) -> Output={measuredHz:F2} Hz (Target={targetNoteHz:F2} Hz, Residual={residualCents:+0.0;-0.0} cents) | TelemetryNote={graph.LatestPitchTelemetry.DetectedNoteName}");

        // Contract docs/08_CONTRACTS.md: steady tone ±30 cents target within ±15 cents after settle at 100% strength
        Assert.InRange(Math.Abs(residualCents), 0.0, 15.0);
    }

    [Fact]
    public void SingingPitchCorrection_ZeroStrengthBypasses_AndUnvoicedNoiseRemainsUnvoiced()
    {
        const int sampleRate = 48000;
        const int blockSize = 256;

        // 1. Strength = 0% leaves +30 cents detuned 220 Hz untouched
        var detunedHz = 220.0 * Math.Pow(2.0, 30.0 / 1200.0); // ~223.85 Hz
        var corrector = new YinPitchCorrector();
        corrector.Configure(sampleRate, new PitchCorrectionSettings
        {
            Enabled = true,
            Key = "A",
            Scale = "minor",
            Strength = 0.0,
            RetuneMs = 40.0
        });

        var tone = new float[blockSize];
        for (var b = 0; b < 40; b++)
        {
            for (var i = 0; i < blockSize; i++)
            {
                tone[i] = 0.3f * MathF.Sin((float)(2.0 * Math.PI * detunedHz * ((b * blockSize) + i) / sampleRate));
            }
            var shift = corrector.AnalyzeBlock(tone);
            Assert.Equal(0f, shift);
        }

        // 2. Unvoiced pseudo-random white noise -> IsVoiced == false and correction decays to 0
        corrector.Reset();
        corrector.Configure(sampleRate, new PitchCorrectionSettings
        {
            Enabled = true,
            Key = "C",
            Scale = "major",
            Strength = 1.0,
            RetuneMs = 40.0
        });

        var rng = new Random(12345);
        var noise = new float[blockSize];
        for (var b = 0; b < 50; b++)
        {
            for (var i = 0; i < blockSize; i++)
            {
                noise[i] = (float)((rng.NextDouble() * 0.4) - 0.2);
            }
            corrector.AnalyzeBlock(noise);
        }

        Assert.False(corrector.LatestTelemetry.IsVoiced);
        Assert.Equal(0f, corrector.CurrentCorrectionSemitones, 3);
    }
}
