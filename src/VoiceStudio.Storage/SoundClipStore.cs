using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using VoiceStudio.Core.Audio;
using VoiceStudio.Core.Diagnostics;

namespace VoiceStudio.Storage;

/// <summary>
/// Giữ tiếng động người dùng tự thêm: mỗi tiếng là một tệp WAV 48 kHz ngắn đặt tên bằng mã ngẫu nhiên, tên hiển thị nằm trong danh-sach.json.
/// Tệp gốc của người dùng không bị đụng tới.
/// </summary>
public sealed class SoundClipStore
{
    public const int MaxClips = 12;
    public const double MaxSeconds = 10;

    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };
    private readonly object _ioLock = new();
    private readonly string _directory;

    public SoundClipStore(string? directory = null)
    {
        _directory = string.IsNullOrWhiteSpace(directory)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VoiceStudio", "sounds")
            : directory;
    }

    private string IndexPath => Path.Combine(_directory, "danh-sach.json");

    public IReadOnlyList<SoundboardClipInfo> LoadAll()
    {
        lock (_ioLock)
        {
            var clips = new List<SoundboardClipInfo>();
            foreach (var item in ReadIndex())
            {
                var path = PathOf(item.Id);
                if (path is null || !File.Exists(path))
                {
                    continue;
                }

                try
                {
                    if (SoundboardSynthesizer.TryDecodeMonoPcm16Wav(File.ReadAllBytes(path)) is { Length: > 0 } samples)
                    {
                        clips.Add(new SoundboardClipInfo(item.Id, item.Name, item.Name, samples));
                    }
                }
                catch (IOException)
                {
                    // Tệp đang bị chương trình khác giữ: bỏ qua lần này, lần mở sau sẽ thấy lại.
                }
            }
            return clips;
        }
    }

    public SoundboardClipInfo Add(string name, float[] samples48kMono)
    {
        ArgumentNullException.ThrowIfNull(samples48kMono);
        lock (_ioLock)
        {
            var items = ReadIndex();
            if (items.Count >= MaxClips)
            {
                throw new InvalidOperationException($"Chỉ giữ được {MaxClips} tiếng. Xóa bớt một tiếng rồi thêm lại.");
            }
            if (samples48kMono.Length < SoundboardSynthesizer.SampleRate / 50)
            {
                throw new InvalidDataException("Tệp này không có tiếng.");
            }

            var clean = string.IsNullOrWhiteSpace(name) ? "Tiếng mới" : name.Trim();
            var clip = new SoundboardClipInfo(Guid.NewGuid().ToString("D"), clean.Length > 24 ? clean[..24].TrimEnd() : clean, clean.Length > 24 ? clean[..24].TrimEnd() : clean, Normalize(samples48kMono));
            Directory.CreateDirectory(_directory);
            var wavPath = PathOf(clip.Id)!;
            File.WriteAllBytes(wavPath, SoundboardSynthesizer.EncodeMonoPcm16Wav(clip.Samples48kMono));
            items.Add(new Item { Id = clip.Id, Name = clip.DisplayNameVi });
            try
            {
                WriteIndex(items);
            }
            catch
            {
                SafeGuard.TryDeleteFile(wavPath);
                throw;
            }
            return clip;
        }
    }

    public bool Remove(string id)
    {
        lock (_ioLock)
        {
            var items = ReadIndex();
            if (items.RemoveAll(i => string.Equals(i.Id, id, StringComparison.OrdinalIgnoreCase)) == 0)
            {
                return false;
            }
            WriteIndex(items);
            if (PathOf(id) is { } path)
            {
                SafeGuard.TryDeleteFile(path);
            }
            return true;
        }
    }

    /// <summary>Đưa tiếng to nhỏ khác nhau về cùng một mức, chừa khoảng trống cho bộ chặn đỉnh.</summary>
    private static float[] Normalize(float[] samples)
    {
        var peak = 0f;
        foreach (var s in samples)
        {
            if (float.IsFinite(s))
            {
                var mag = Math.Abs(s);
                if (mag > peak) peak = mag;
            }
        }
        if (peak < 1e-4f)
        {
            throw new InvalidDataException("Tệp này không có tiếng.");
        }
        var gain = Math.Min(8f, 0.72f / peak);
        var normalized = new float[samples.Length];
        for (var i = 0; i < samples.Length; i++)
        {
            var s = samples[i];
            normalized[i] = float.IsFinite(s) ? s * gain : 0f;
        }
        return normalized;
    }

    // Chỉ nhận mã GUID để không ai chèn được đường dẫn lạ vào tệp danh sách.
    private string? PathOf(string id) => Guid.TryParseExact(id, "D", out var guid) ? Path.Combine(_directory, $"{guid:D}.wav") : null;

    private List<Item> ReadIndex()
    {
        try
        {
            var raw = File.Exists(IndexPath) ? JsonSerializer.Deserialize<List<Item>>(File.ReadAllText(IndexPath, Encoding.UTF8)) : null;
            return raw is null ? [] : raw.Where(i => i is not null && !string.IsNullOrWhiteSpace(i.Id)).ToList();
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            return [];
        }
    }

    private void WriteIndex(List<Item> items)
    {
        Directory.CreateDirectory(_directory);
        var draft = $"{IndexPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(draft, JsonSerializer.Serialize(items, JsonOpts), new UTF8Encoding(false));
            File.Move(draft, IndexPath, overwrite: true);
        }
        finally
        {
            SafeGuard.TryDeleteFile(draft);
        }
    }

    private sealed class Item
    {
        [JsonPropertyName("id")]
        public string Id { get; set; } = string.Empty;

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;
    }
}
