using System.Diagnostics;
using VoiceStudio.Core.Diagnostics;
using VoiceStudio.Dsp;
using Xunit;
using Xunit.Abstractions;

namespace VoiceStudio.Dsp.Tests;

/// <summary>
/// M1 V17 & M2 V-03 WSOLA Zero-Alloc Pitch Shifter Accuracy & Latency Tests.
/// </summary>
public sealed class PitchSpikeTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(12.0, 440.0)]
    [InlineData(-12.0, 110.0)]
    [InlineData(3.0, 261.63)]
    [InlineData(-3.0, 185.00)]
    public void WsolaPitchProcessor_Shifts220HzSine_WithinTwoPercentTarget(
        double semitones,
        double expectedHz)
    {
        const int sampleRate = 48000;
        const int blockSize = 256;
        const int totalBlocks = 300; // ~1.6 seconds

        using var processor = new WsolaPitchProcessor();
        processor.Configure(sampleRate, semitones);

        var totalSamples = totalBlocks * blockSize;
        var input = new float[totalSamples];
        var result = new float[totalSamples];

        for (var i = 0; i < totalSamples; i++)
        {
            input[i] = 0.5f * MathF.Sin(2f * MathF.PI * 220f * i / sampleRate);
        }

        var timingsMs = new double[totalBlocks];
        var tickToMs = 1000.0 / Stopwatch.Frequency;

        for (var b = 0; b < totalBlocks; b++)
        {
            var offset = b * blockSize;
            var swStart = Stopwatch.GetTimestamp();
            processor.Process(input.AsSpan(offset, blockSize), result.AsSpan(offset, blockSize));
            timingsMs[b] = (Stopwatch.GetTimestamp() - swStart) * tickToMs;
        }

        Assert.All(result, s => Assert.True(float.IsFinite(s)));

        const int analysisLen = 32768;
        var analysisSlice = result.AsSpan(totalSamples - analysisLen, analysisLen);
        var peakHz = FindDominantFrequencyHz(analysisSlice, sampleRate, minHz: 70.0, maxHz: 700.0, stepHz: 0.5);

        var stats = BenchmarkStats.Summarize(timingsMs.Skip(20));
        var latencyMs = processor.AlgorithmicLatencySamples * 1000.0 / sampleRate;

        output.WriteLine(
            $"[WSOLA {semitones:+0;-0} st] Expected={expectedHz:F2} Hz, Measured={peakHz:F2} Hz | " +
            $"AlgoLatency={processor.AlgorithmicLatencySamples} samples ({latencyMs:F2} ms) | " +
            $"Block256 CPU p50={stats.P50:F4} ms, p95={stats.P95:F4} ms");

        Assert.InRange(peakHz, expectedHz * 0.98, expectedHz * 1.02);
        Assert.True(stats.P95 < 2.67, $"Block processing p95 ({stats.P95:F3} ms) exceeded 50% real-time budget");
    }

    public static double FindDominantFrequencyHz(
        ReadOnlySpan<float> signal,
        int sampleRate,
        double minHz,
        double maxHz,
        double stepHz)
    {
        var bestHz = minHz;
        var bestPower = double.NegativeInfinity;
        var n = signal.Length;

        for (var freq = minHz; freq <= maxHz; freq += stepHz)
        {
            var omega = 2.0 * Math.PI * freq / sampleRate;
            var coeff = 2.0 * Math.Cos(omega);
            var s0 = 0.0;
            var s1 = 0.0;
            var s2 = 0.0;

            for (var i = 0; i < n; i++)
            {
                var w = 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * i / (n - 1)));
                s0 = (signal[i] * w) + (coeff * s1) - s2;
                s2 = s1;
                s1 = s0;
            }

            var power = (s1 * s1) + (s2 * s2) - (coeff * s1 * s2);
            if (power > bestPower)
            {
                bestPower = power;
                bestHz = freq;
            }
        }

        return bestHz;
    }
}
