using System.Text.Json.Serialization;

namespace VoiceStudio.Core.Contracts;

public sealed class RecordingEntry
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = Guid.NewGuid().ToString("D");

    [JsonPropertyName("filePath")]
    public string FilePath { get; set; } = string.Empty;

    [JsonPropertyName("fileName")]
    public string FileName { get; set; } = string.Empty;

    [JsonPropertyName("createdAtUtc")]
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;

    [JsonPropertyName("durationSeconds")]
    public double DurationSeconds { get; set; }

    [JsonPropertyName("sizeBytes")]
    public long SizeBytes { get; set; }

    [JsonPropertyName("sampleRate")]
    public int SampleRate { get; set; } = 48000;

    [JsonPropertyName("channels")]
    public int Channels { get; set; } = 1;

    [JsonIgnore]
    public string FormattedSummary
    {
        get
        {
            var ts = TimeSpan.FromSeconds(Math.Max(0, DurationSeconds));
            var durText = $"{(int)ts.TotalMinutes:D2}:{ts.Seconds:D2}.{ts.Milliseconds / 100}";
            var sizeText = SizeBytes >= 1024 * 1024
                ? $"{SizeBytes / (1024.0 * 1024.0):F2} MiB"
                : $"{Math.Max(1.0, SizeBytes / 1024.0):F0} KiB";
            var localTime = CreatedAtUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm");
            return $"{durText}  ·  {sizeText}  ·  {SampleRate / 1000} kHz  ·  {localTime}";
        }
    }
}

public sealed record PartialRecordingCandidate(
    string PartialPath,
    string FileName,
    long SizeBytes,
    DateTimeOffset LastModifiedUtc,
    double EstimatedDurationSeconds);
