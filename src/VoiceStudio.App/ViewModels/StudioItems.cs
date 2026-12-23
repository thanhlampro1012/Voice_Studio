using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Media;
using VoiceStudio.App.Services;
using VoiceStudio.Core.Contracts;
using VoiceStudio.Core.Diagnostics;

namespace VoiceStudio.App.ViewModels;

/// <summary>Một lựa chọn trong danh sách: mã để lưu, chữ để đọc.</summary>
/// <remarks>Danh sách lựa chọn không bao giờ dựng lại, chỉ đổi chữ. Dựng lại thì hộp chọn sẽ tự bỏ chọn và ghi đè cài đặt.</remarks>
public class Choice(string id, string vietnamese, string english) : ObservableObject
{
    private bool _english;

    public string Id { get; } = id;
    public string Label => _english ? english : vietnamese;

    public void Speak(bool useEnglish)
    {
        _english = useEnglish;
        OnPropertyChanged(nameof(Label));
    }

    public override string ToString() => Label;
}

public sealed class HotkeyChoice(string id, string vietnamese, string english, HotkeyBinding? binding) : Choice(id, vietnamese, english)
{
    public HotkeyBinding? Binding { get; } = binding;
}

/// <summary>Một mục trong phần xem máy đang thế nào.</summary>
public sealed record HealthRow(string Title, string Status, string Guidance, HealthSeverity Severity);

/// <summary>Một ô giọng: tên và gương mặt.</summary>
public sealed record VoiceCard(PresetDefinition Preset, string Name, VoiceLook Look)
{
    public double Pitch => Preset.Voice.PitchSemitones;
    public double Echo => Math.Max(Preset.Voice.EchoWet, Preset.Voice.ReverbWet);
    public override string ToString() => Name;
}

/// <summary>Một ô tiếng động. Đang kêu thì màu dâng lên theo thời gian còn lại.</summary>
public sealed class SoundPad(string id, string name, string keyLabel, Color fill, Color ink, bool isUser) : ObservableObject
{
    private double _progress;

    public string Id { get; } = id;
    public string Name { get; } = name;
    public string KeyLabel { get; } = keyLabel;
    public Color Fill { get; } = fill;
    public Color Ink { get; } = ink;
    public bool IsUser { get; } = isUser;

    public double Progress
    {
        get => _progress;
        set
        {
            if (SetProperty(ref _progress, value))
            {
                OnPropertyChanged(nameof(IsPlaying));
            }
        }
    }

    public bool IsPlaying => _progress > 0;
    public override string ToString() => Name;
}

/// <summary>Một dòng trong danh sách bản thu.</summary>
public sealed partial class RecordingRow(RecordingEntry entry, bool english) : ObservableObject
{
    private float[]? _peaks;
    private double _progress;
    private bool _isPlaying;

    public RecordingEntry Entry { get; } = entry;
    public string Title { get; } = TitleOf(entry, english);
    public string Meta { get; } = MetaOf(entry, english);

    public float[]? Peaks { get => _peaks; set => SetProperty(ref _peaks, value); }
    public double Progress { get => _progress; set => SetProperty(ref _progress, value); }
    public bool IsPlaying { get => _isPlaying; set => SetProperty(ref _isPlaying, value); }
    public override string ToString() => Title;

    /// <summary>Tệp do máy tự đặt tên (rec_20261223_141502_ab12) thì hiện giờ thu cho dễ nhớ; tệp đã đổi tên thì hiện đúng tên.</summary>
    public static string TitleOf(RecordingEntry entry, bool english)
    {
        var stem = Path.GetFileNameWithoutExtension(entry.FileName);
        var auto = AutoName().Match(stem);
        if (auto.Success && DateTime.TryParseExact(auto.Groups[1].Value, "yyyyMMdd_HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var at))
        {
            var rest = auto.Groups[2].Value.Replace("_recovered", english ? " (recovered)" : " (cứu lại)", StringComparison.Ordinal);
            return (english ? $"Take at {at:HH:mm}" : $"Bản thu lúc {at:HH:mm}") + rest;
        }
        return stem;
    }

    private static string MetaOf(RecordingEntry entry, bool english)
    {
        var ts = TimeSpan.FromSeconds(entry.DurationSeconds);
        var local = entry.CreatedAtUtc.ToLocalTime();
        var day = local.Date == DateTime.Today ? (english ? "today" : "hôm nay")
            : local.Date == DateTime.Today.AddDays(-1) ? (english ? "yesterday" : "hôm qua")
            : local.ToString("d/M/yyyy", CultureInfo.InvariantCulture);
        return $"{(int)ts.TotalMinutes}:{ts.Seconds:D2}, {day}";
    }

    [GeneratedRegex(@"^rec_(\d{8}_\d{6})_[0-9a-zA-Z]+(.*)$")]
    private static partial Regex AutoName();
}
