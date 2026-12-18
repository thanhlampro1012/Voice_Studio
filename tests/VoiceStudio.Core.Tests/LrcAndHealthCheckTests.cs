using VoiceStudio.Core.Contracts;
using VoiceStudio.Core.Diagnostics;
using VoiceStudio.Core.Karaoke;
using Xunit;

namespace VoiceStudio.Core.Tests;

public sealed class LrcAndHealthCheckTests
{
    [Fact]
    public void LrcDocument_ParsesTimestamps_HandlesMalformedLines_AndRejectsOversizedPayloads()
    {
        const string sampleLrc = """
        [ti:Bài Hát Thử Nghiệm]
        [ar:Voice Studio]
        [offset:0]
        malformed line without timestamp
        [99:88.00]invalid seconds >= 60 ignored
        [00:05.00]Dòng mở đầu tiếng Việt
        [00:12.50][00:30.00]Điệp khúc <00:13.00>lặp lại
        [00:20.250]Câu hát giữa bài
        """;

        var doc = LrcDocument.Parse(sampleLrc);
        Assert.Equal("Bài Hát Thử Nghiệm", doc.Title);
        Assert.Equal("Voice Studio", doc.Artist);
        Assert.Equal(4, doc.Lines.Count);
        Assert.Equal("Điệp khúc lặp lại", doc.Lines[1].Text);

        var beforeFirst = doc.GetActiveLineAt(TimeSpan.FromSeconds(2));
        Assert.Null(beforeFirst.CurrentLine);
        Assert.Equal("Dòng mở đầu tiếng Việt", beforeFirst.NextLine?.Text);

        var at15s = doc.GetActiveLineAt(TimeSpan.FromSeconds(15));
        Assert.Equal("Điệp khúc lặp lại", at15s.CurrentLine?.Text);
        Assert.Equal("Câu hát giữa bài", at15s.NextLine?.Text);

        var at35s = doc.GetActiveLineAt(TimeSpan.FromSeconds(35));
        Assert.Equal("Điệp khúc lặp lại", at35s.CurrentLine?.Text);
        Assert.Null(at35s.NextLine);

        // Oversized > 512 KiB rejected
        var oversized = "[00:01.00]" + new string('A', LrcDocument.MaxLrcBytes + 100);
        Assert.Throws<InvalidDataException>(() => LrcDocument.Parse(oversized));
    }

    [Fact]
    public void AudioHealthCheckService_ReportsTruthfulDiagnostics_ForPermissionsFeedbackAndBuffers()
    {
        var captures = new List<AudioDeviceInfo>
        {
            new("mic-1", "USB Microphone", AudioDeviceFlow.Capture, true, true, new(48000, 1, 16, false))
        };
        var renders = new List<AudioDeviceInfo>
        {
            new("spk-1", "Speakers (Realtek Audio)", AudioDeviceFlow.Render, true, true, new(48000, 2, 32, true), IsLikelySpeaker: true)
        };

        var settings = AppSettings.CreateDefault();
        settings.InputEndpointId = "mic-1";
        settings.MonitorEnabled = true;
        settings.MonitorEndpointId = "spk-1";

        var meter = new MeterSnapshot(-12f, -18f, -6f, -12f, ClipCount: 35, UnderrunCount: 25, OverrunCount: 0, LatencyMs: 42.0);
        var report = AudioHealthCheckService.Evaluate(
            settings,
            captures,
            renders,
            EngineState.Live,
            AudioErrorCode.None,
            meter,
            new AudioFormatInfo(48000, 1, 16, false));

        Assert.Equal(5, report.Items.Count);
        Assert.Contains(report.Items, i => i.Id == "monitor" && i.Severity == HealthSeverity.Warning);
        Assert.Contains(report.Items, i => i.Id == "clip" && i.Severity == HealthSeverity.Warning);
        Assert.Contains(report.Items, i => i.Id == "perf" && i.Severity == HealthSeverity.Warning);

        // Denied mic permission elevates mic item to ActionRequired
        var deniedReport = AudioHealthCheckService.Evaluate(
            settings,
            captures,
            renders,
            EngineState.Error,
            AudioErrorCode.MicDenied,
            MeterSnapshot.Silent,
            null);
        Assert.Contains(deniedReport.Items, i => i.Id == "mic" && i.Severity == HealthSeverity.ActionRequired);
    }
}
