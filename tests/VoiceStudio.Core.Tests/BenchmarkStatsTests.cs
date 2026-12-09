using VoiceStudio.Core.Diagnostics;
using Xunit;

namespace VoiceStudio.Core.Tests;

public sealed class BenchmarkStatsTests
{
    [Fact]
    public void NearestRankPercentile_ComputesExactP50AndP95()
    {
        // 20 samples 1..20 -> P50 = rank 10 -> 10, P95 = rank 19 -> 19
        var samples = Enumerable.Range(1, 20).Select(x => (double)x).ToList();
        var summary = BenchmarkStats.Summarize(samples);

        Assert.Equal(1d, summary.Min);
        Assert.Equal(10d, summary.P50);
        Assert.Equal(19d, summary.P95);
        Assert.Equal(20d, summary.Max);
    }

    [Fact]
    public void FormatCsvRow_MatchesTemplateColumnCount()
    {
        var row = BenchmarkStats.FormatCsvRow(
            "abc1234",
            "2026-12-09",
            "DevPC",
            "Win11",
            "Ryzen 5 7535HS",
            15.25,
            "OFF",
            "dsp_block_p95",
            "ms",
            0.01,
            0.02,
            0.01,
            0.02,
            "<2.67 ms",
            "PASS",
            "artifacts/qa/benchmark.csv");

        Assert.Equal(16, row.Split(',').Length);
    }
}
