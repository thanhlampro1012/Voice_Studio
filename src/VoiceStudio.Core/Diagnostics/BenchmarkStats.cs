using System.Globalization;

namespace VoiceStudio.Core.Diagnostics;

public sealed record BenchmarkSummary(
    double Min,
    double P50,
    double P95,
    double Max,
    double Mean);

public static class BenchmarkStats
{
    /// <summary>
    /// Nearest-rank percentile per docs/11_QUALITY_GATES.md.
    /// </summary>
    public static double NearestRankPercentile(IReadOnlyList<double> sortedAscending, double percentile)
    {
        if (sortedAscending.Count == 0)
        {
            return 0d;
        }

        var clampedP = Math.Clamp(percentile, 0d, 100d);
        if (clampedP <= 0d)
        {
            return sortedAscending[0];
        }

        var rank = (int)Math.Ceiling((clampedP / 100d) * sortedAscending.Count);
        var index = Math.Clamp(rank - 1, 0, sortedAscending.Count - 1);
        return sortedAscending[index];
    }

    public static BenchmarkSummary Summarize(IEnumerable<double> samples)
    {
        var list = samples.Where(double.IsFinite).OrderBy(x => x).ToList();
        if (list.Count == 0)
        {
            return new BenchmarkSummary(0d, 0d, 0d, 0d, 0d);
        }

        return new BenchmarkSummary(
            list[0],
            NearestRankPercentile(list, 50d),
            NearestRankPercentile(list, 95d),
            list[^1],
            list.Average());
    }

    public static string FormatCsvRow(
        string commit,
        string dateIso,
        string device,
        string os,
        string cpu,
        double ramGb,
        string mode,
        string metric,
        string unit,
        double run1,
        double run2,
        double run3,
        double p95OrSummary,
        string target,
        string status,
        string evidence)
    {
        static string Esc(string s) => s.Contains(',') || s.Contains('"')
            ? $"\"{s.Replace("\"", "\"\"")}\""
            : s;

        return string.Join(",",
            Esc(commit),
            Esc(dateIso),
            Esc(device),
            Esc(os),
            Esc(cpu),
            ramGb.ToString("0.00", CultureInfo.InvariantCulture),
            Esc(mode),
            Esc(metric),
            Esc(unit),
            run1.ToString("0.###", CultureInfo.InvariantCulture),
            run2.ToString("0.###", CultureInfo.InvariantCulture),
            run3.ToString("0.###", CultureInfo.InvariantCulture),
            p95OrSummary.ToString("0.###", CultureInfo.InvariantCulture),
            Esc(target),
            Esc(status),
            Esc(evidence));
    }
}
