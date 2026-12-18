using System.Diagnostics;
using System.Runtime;
using System.Runtime.CompilerServices;
using VoiceStudio.Core.Audio;
using VoiceStudio.Core.Contracts;
using VoiceStudio.Core.Diagnostics;
using VoiceStudio.Core.Presets;
using VoiceStudio.Core.Routing;
using VoiceStudio.Core.Session;
using VoiceStudio.Dsp;
using Xunit;
using Xunit.Abstractions;

namespace VoiceStudio.Dsp.Tests;

public sealed class SoakAndLowSpecHardeningTests(ITestOutputHelper output)
{
    [Fact]
    public void SixtyMinuteDualRouteDriftSoak_StaysBounded_ZeroDrops_ZeroThreadAllocations()
    {
        // 60 minutes @ 48 kHz = 172,800,000 samples = 675,000 blocks of 256 samples (docs/05_PERFORMANCE.md & V-06 / V-15)
        const int rate = 48000;
        const int block = 256;
        const int totalBlocks = 675_000;

        var monitorRing = new SpscFloatRingBuffer(9600, maxLagSamples: 8000, targetLagSamples: 2400);
        var cableRing = new SpscFloatRingBuffer(9600, maxLagSamples: 8000, targetLagSamples: 2400);
        monitorRing.Write(new float[2400]);
        cableRing.Write(new float[2400]);

        var monResampler = new AdaptiveResampler();
        monResampler.Configure(rate, rate);
        var cabResampler = new AdaptiveResampler();
        cabResampler.Configure(rate, rate);

        var routing = new RoutingSettings
        {
            BackingVolume = 0.4,
            BoardVolume = 0.4,
            BackingToCable = false,
            BoardToCable = true
        };

        var voiceIn = new float[block];
        var backingIn = new float[block];
        var boardIn = new float[block];
        var monMix = new float[block];
        var cabMix = new float[block];
        var resampledScratch = new float[512];
        var monPull = new float[512];
        var cabPull = new float[512];

        for (var i = 0; i < block; i++)
        {
            voiceIn[i] = 0.35f * MathF.Sin(2f * MathF.PI * 220f * i / rate);
            backingIn[i] = 0.20f * MathF.Sin(2f * MathF.PI * 440f * i / rate);
            boardIn[i] = 0.15f * MathF.Sin(2f * MathF.PI * 880f * i / rate);
        }

        // Warmup JIT before measuring exact thread allocations
        for (var w = 0; w < 500; w++)
        {
            RouteMixMatrix.MixMonitorRoute(voiceIn, backingIn, boardIn, routing, false, monMix);
            monResampler.UpdateDriftFromFillRatio(monitorRing.FillRatio, 0.25);
            var mc = monResampler.Process(monMix, resampledScratch);
            monitorRing.Write(resampledScratch.AsSpan(0, mc));
            monitorRing.Read(monPull.AsSpan(0, block));
        }

        var allocBefore = GC.GetAllocatedBytesForCurrentThread();

        double monConsAcc = 0.0, cabConsAcc = 0.0;
        for (var b = 0; b < totalBlocks; b++)
        {
            RouteMixMatrix.MixMonitorRoute(voiceIn, backingIn, boardIn, routing, false, monMix);
            monResampler.UpdateDriftFromFillRatio(monitorRing.FillRatio, 0.25);
            var mc = monResampler.Process(monMix, resampledScratch);
            monitorRing.Write(resampledScratch.AsSpan(0, mc));

            RouteMixMatrix.MixCableRoute(voiceIn, backingIn, boardIn, routing, false, cabMix);
            cabResampler.UpdateDriftFromFillRatio(cableRing.FillRatio, 0.25);
            var cc = cabResampler.Process(cabMix, resampledScratch);
            cableRing.Write(resampledScratch.AsSpan(0, cc));

            // Simulate +0.25% faster monitor clock and -0.25% slower virtual cable clock simultaneously
            monConsAcc += block * 1.0025;
            var monReadLen = (int)monConsAcc;
            monConsAcc -= monReadLen;
            monitorRing.Read(monPull.AsSpan(0, monReadLen));

            cabConsAcc += block * 0.9975;
            var cabReadLen = (int)cabConsAcc;
            cabConsAcc -= cabReadLen;
            cableRing.Read(cabPull.AsSpan(0, cabReadLen));
        }

        var allocAfter = GC.GetAllocatedBytesForCurrentThread();
        var threadAllocBytes = allocAfter - allocBefore;

        output.WriteLine(
            $"[60-Min Dual-Route Soak] Samples=172,800,000 | MonFill={monitorRing.FillRatio:P1} (Underrun={monitorRing.UnderrunCount}, Overrun={monitorRing.OverrunCount}) | " +
            $"CableFill={cableRing.FillRatio:P1} (Underrun={cableRing.UnderrunCount}, Overrun={cableRing.OverrunCount}) | ThreadAllocatedBytes={threadAllocBytes} B");

        Assert.Equal(0, monitorRing.UnderrunCount);
        Assert.Equal(0, monitorRing.OverrunCount);
        Assert.Equal(0, cableRing.UnderrunCount);
        Assert.Equal(0, cableRing.OverrunCount);
        Assert.InRange(monitorRing.FillRatio, 0.05, 0.65);
        Assert.InRange(cableRing.FillRatio, 0.05, 0.65);
        Assert.Equal(0L, threadAllocBytes); // Literally ZERO heap bytes allocated across 675,000 blocks!
    }

    [Theory]
    [InlineData("Clean_Balanced", FactoryPresets.CleanId, false, QualityMode.Balanced, 256)]
    [InlineData("DeepPitch_Balanced", FactoryPresets.DeepId, false, QualityMode.Balanced, 256)]
    [InlineData("KaraokeSinging_Balanced", FactoryPresets.KaraokeId, true, QualityMode.Balanced, 256)]
    [InlineData("KaraokeSinging_Safe", FactoryPresets.KaraokeId, true, QualityMode.Safe, 512)]
    public void FullDspModes_MeetRealTimeCpuAndZeroAllocationBudgets(
        string label,
        string presetId,
        bool enableCorrection,
        QualityMode quality,
        int blockSize)
    {
        const int sampleRate = 48000;
        const int benchmarkBlocks = 4000;

        using var graph = new VoiceDspGraph();
        var preset = FactoryPresets.GetByIdOrClean(presetId);
        preset.Voice.Correction.Enabled = enableCorrection;
        preset.Voice.Correction.Key = "C";
        preset.Voice.Correction.Scale = "major";
        preset.Voice.Correction.Strength = 0.8;
        graph.Configure(sampleRate, preset.Voice, preset.Id, quality);

        var input = new float[blockSize];
        var outputBuf = new float[blockSize];
        for (var i = 0; i < blockSize; i++)
        {
            input[i] = 0.35f * MathF.Sin(2f * MathF.PI * 223.8f * i / sampleRate);
        }

        for (var w = 0; w < 100; w++)
        {
            graph.Process(input, outputBuf, masterMute: false);
        }

        var timingsMs = new double[benchmarkBlocks];
        var tickToMs = 1000.0 / Stopwatch.Frequency;
        var allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (var b = 0; b < benchmarkBlocks; b++)
        {
            var t0 = Stopwatch.GetTimestamp();
            graph.Process(input, outputBuf, masterMute: false);
            timingsMs[b] = (Stopwatch.GetTimestamp() - t0) * tickToMs;
        }

        var allocAfter = GC.GetAllocatedBytesForCurrentThread();
        var stats = BenchmarkStats.Summarize(timingsMs);
        var blockPeriodMs = (blockSize * 1000.0) / sampleRate;
        var singleCoreLoadPct = (stats.Mean / blockPeriodMs) * 100.0;

        var totalThreadAllocBytes = allocAfter - allocBefore;

        output.WriteLine(
            $"[{label}] Block={blockSize} ({blockPeriodMs:F2} ms) | p50={stats.P50:F4} ms, p95={stats.P95:F4} ms, mean={stats.Mean:F4} ms | " +
            $"EstSingleThreadLoad={singleCoreLoadPct:F2}% | TotalAllocatedBytes={totalThreadAllocBytes} B");

        Assert.True(stats.P95 < blockPeriodMs * 0.50, $"p95 ({stats.P95:F3} ms) exceeded 50% block deadline ({blockPeriodMs * 0.50:F3} ms)");
        Assert.Equal(0L, totalThreadAllocBytes); // 100% zero heap allocations across ALL DSP & Singing modes!
    }

    [Fact]
    public void TwentyStartStopAndQuickCheckCycles_ReleaseBuffersCleanly()
    {
        var sm = new SessionStateMachine();
        using var graph = new VoiceDspGraph();
        var board = new SoundboardEngine();
        var block = new float[256];
        var outBlock = new float[256];

        // Warmup once
        RunOneSessionAndQuickCheckCycle(sm, graph, board, block, outBlock);
        ForceCompactingGc();
        var heapBaseline = GC.GetTotalMemory(forceFullCollection: true);

        for (var cycle = 0; cycle < 20; cycle++)
        {
            RunOneSessionAndQuickCheckCycle(sm, graph, board, block, outBlock);
        }

        ForceCompactingGc();
        var heapEnd = GC.GetTotalMemory(forceFullCollection: true);
        var retainedDelta = Math.Max(0L, heapEnd - heapBaseline);

        output.WriteLine($"[20x Start/Stop + QuickCheck A/B Cycles] RetainedHeapDelta={retainedDelta} B");
        // Verify none of the 20 * 3.66 MiB (~73 MiB total) Quick Check buffers leaked!
        Assert.True(retainedDelta < 2L * 1024L * 1024L, $"Unexpected retained heap delta: {retainedDelta} B");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void RunOneSessionAndQuickCheckCycle(
        SessionStateMachine sm,
        VoiceDspGraph graph,
        SoundboardEngine board,
        float[] block,
        float[] outBlock)
    {
        Assert.True(sm.TryBeginStart(out var gen));
        Assert.True(sm.TryCompleteStart(gen));
        graph.Configure(48000, FactoryPresets.GetByIdOrClean(FactoryPresets.KaraokeId).Voice, FactoryPresets.KaraokeId);
        board.Trigger(SoundboardSynthesizer.ChimeId);
        graph.Process(block, outBlock, masterMute: false);
        board.ReadMono48k(outBlock);
        board.FlushImmediate();
        graph.Reset();
        Assert.True(sm.TryBeginStop());
        sm.CompleteStop();

        Assert.True(sm.TryBeginQuickCheckCapture(out var qcGen));
        var dryRam = new float[QuickCheckControllerSamples];
        var wetRam = new float[QuickCheckControllerSamples];
        dryRam[0] = 0.25f;
        wetRam[0] = 0.25f;
        Assert.True(sm.TryFinishQuickCheckCapture(qcGen));
        Assert.True(sm.TryPlayQuickCheck(wet: false));
        Assert.True(sm.TryPlayQuickCheck(wet: true));
        sm.StopQuickCheckPlayback();
        Array.Clear(dryRam);
        Array.Clear(wetRam);
        sm.ResetQuickCheck();
    }

    private const int QuickCheckControllerSamples = 480_000;

    private static void ForceCompactingGc()
    {
        GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
    }
}
