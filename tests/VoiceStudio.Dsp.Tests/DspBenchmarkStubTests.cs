using System.Diagnostics;
using VoiceStudio.Core.Contracts;
using VoiceStudio.Core.Diagnostics;
using VoiceStudio.Dsp;
using Xunit;
using Xunit.Abstractions;

namespace VoiceStudio.Dsp.Tests;

public sealed class DspBenchmarkStubTests(ITestOutputHelper output)
{
    [Fact]
    public void DspBlockBenchmarkStub_StaysWellBelowRealTimeDeadline()
    {
        const int sampleRate = 48000;
        const int blockSamples = 256; // 5.333 ms block budget
        const int iterations = 1000;

        using var graph = new DspGraphStub();
        graph.Configure(sampleRate, new VoiceSettings { InputGainDb = 3.0 });

        var input = new float[blockSamples];
        var buffer = new float[blockSamples];
        for (var i = 0; i < blockSamples; i++)
        {
            input[i] = 0.25f * MathF.Sin(2f * MathF.PI * 220f * i / sampleRate);
        }

        // Warmup JIT
        for (var w = 0; w < 50; w++)
        {
            graph.Process(input, buffer, masterMute: false);
        }

        var durationsMs = new double[iterations];
        var tickToMs = 1000.0 / Stopwatch.Frequency;
        for (var i = 0; i < iterations; i++)
        {
            var start = Stopwatch.GetTimestamp();
            graph.Process(input, buffer, masterMute: false);
            var elapsed = Stopwatch.GetTimestamp() - start;
            durationsMs[i] = elapsed * tickToMs;
        }

        var summary = BenchmarkStats.Summarize(durationsMs);
        output.WriteLine($"M0 DSP stub 256-sample @ 48kHz (1000 runs): p50={summary.P50:F5} ms, p95={summary.P95:F5} ms, max={summary.Max:F5} ms");

        // Block period is 5.333 ms; M0 stub must be well below 2.67 ms (50% block budget).
        Assert.True(summary.P95 < 2.67, $"Expected p95 < 2.67 ms, got {summary.P95:F4} ms");
    }
}
