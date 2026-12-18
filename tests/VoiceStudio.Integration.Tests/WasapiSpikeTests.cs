using System.Diagnostics;
using VoiceStudio.Audio;
using VoiceStudio.Core.Contracts;
using VoiceStudio.Core.Diagnostics;
using Xunit;
using Xunit.Abstractions;

namespace VoiceStudio.Integration.Tests;

public sealed class WasapiSpikeTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(12.0, 440.0)]
    [InlineData(-12.0, 110.0)]
    public void SmbPitchProcessor_Shifts220HzSine_AndReportsHigherStftLatency(double semitones, double expectedHz)
    {
        const int sampleRate = 48000;
        const int blockSize = 256;
        const int totalBlocks = 300;

        using var smb = new SmbPitchProcessor(fftSize: 2048, oversampling: 4);
        smb.Configure(sampleRate, semitones);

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
            smb.Process(input.AsSpan(offset, blockSize), result.AsSpan(offset, blockSize));
            timingsMs[b] = (Stopwatch.GetTimestamp() - swStart) * tickToMs;
        }

        var stats = BenchmarkStats.Summarize(timingsMs.Skip(20));
        var latencyMs = smb.AlgorithmicLatencySamples * 1000.0 / sampleRate;

        // Goertzel peak check on last 32768 samples
        var slice = result.AsSpan(totalSamples - 32768, 32768);
        var bestHz = 70.0;
        var bestPow = double.NegativeInfinity;
        for (var f = 70.0; f <= 700.0; f += 0.5)
        {
            var w0 = 2.0 * Math.PI * f / sampleRate;
            var c = 2.0 * Math.Cos(w0);
            double s1 = 0, s2 = 0;
            for (var i = 0; i < slice.Length; i++)
            {
                var win = 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * i / (slice.Length - 1)));
                var s0 = (slice[i] * win) + (c * s1) - s2;
                s2 = s1;
                s1 = s0;
            }
            var pow = (s1 * s1) + (s2 * s2) - (c * s1 * s2);
            if (pow > bestPow)
            {
                bestPow = pow;
                bestHz = f;
            }
        }

        output.WriteLine(
            $"[SMB_STFT {semitones:+0;-0} st] Expected={expectedHz:F1} Hz, Measured={bestHz:F2} Hz | " +
            $"AlgoLatency={smb.AlgorithmicLatencySamples} samples ({latencyMs:F2} ms) | " +
            $"Block256 CPU p50={stats.P50:F4} ms, p95={stats.P95:F4} ms");

        Assert.InRange(bestHz, expectedHz * 0.98, expectedHz * 1.02);
    }

    [Fact]
    public void WasapiDeviceService_EnumeratesReadOnlyMetadata_WithoutOpeningCaptureStreams()
    {
        // Read-only endpoint metadata query (does NOT open microphone capture or activate audio hardware).
        using var svc = new WasapiDeviceService();
        var renders = svc.EnumerateDevicesWithFormats(AudioDeviceFlow.Render);
        var captures = svc.EnumerateDevicesWithFormats(AudioDeviceFlow.Capture);

        Assert.NotNull(renders);
        Assert.NotNull(captures);

        var hasCable = renders.Any(r => r.IsLikelyVirtualCable);
        output.WriteLine($"Detected Windows Render endpoints: {renders.Count}, Capture endpoints: {captures.Count}, VirtualCableInstalled={hasCable}");
        foreach (var r in renders)
        {
            output.WriteLine($"  [Render] {r.FriendlyName} | Format={r.NativeFormat} | Default={r.IsDefault} | Cable={r.IsLikelyVirtualCable}");
        }
        foreach (var c in captures)
        {
            output.WriteLine($"  [Capture] {c.FriendlyName} | Format={c.NativeFormat} | Default={c.IsDefault} | Cable={c.IsLikelyVirtualCable}");
        }
    }
}
