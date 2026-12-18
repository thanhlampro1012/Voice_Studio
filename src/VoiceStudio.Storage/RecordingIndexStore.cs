using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using VoiceStudio.Core.Contracts;

namespace VoiceStudio.Storage;

/// <summary>
/// Tracks ONLY Voice Studio's own recordings in recordings-index.json (never scans user's entire disk per docs/02_UX.md),
/// and discovers unfinalized .wav.partial files in the active recording directory for crash recovery (V-10, SYS-09).
/// </summary>
public sealed class RecordingIndexStore
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _indexFilePath;
    private readonly object _sync = new();

    public RecordingIndexStore(string? indexFilePath = null)
    {
        _indexFilePath = string.IsNullOrWhiteSpace(indexFilePath)
            ? GetDefaultIndexPath()
            : indexFilePath;
    }

    public static string GetDefaultIndexPath()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(localAppData, "VoiceStudio", "recordings-index.json");
    }

    public static string GetDefaultRecordingDirectory()
    {
        var myMusic = Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
        if (string.IsNullOrWhiteSpace(myMusic))
        {
            myMusic = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        }
        return Path.Combine(myMusic, "Voice Studio");
    }

    public IReadOnlyList<RecordingEntry> LoadEntries()
    {
        lock (_sync)
        {
            var doc = LoadDocumentNoLock();
            return doc.Entries
                .Where(e => !string.IsNullOrWhiteSpace(e.FilePath) && File.Exists(e.FilePath))
                .OrderByDescending(e => e.CreatedAtUtc)
                .ToList();
        }
    }

    public void AddEntry(RecordingEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        lock (_sync)
        {
            var doc = LoadDocumentNoLock();
            doc.Entries.RemoveAll(e =>
                string.Equals(e.Id, entry.Id, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(e.FilePath, entry.FilePath, StringComparison.OrdinalIgnoreCase));
            doc.Entries.Insert(0, entry);
            SaveDocumentNoLock(doc);
        }
    }

    public bool RemoveEntry(string id, bool deleteFileFromDisk)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }

        lock (_sync)
        {
            var doc = LoadDocumentNoLock();
            var match = doc.Entries.FirstOrDefault(e => string.Equals(e.Id, id, StringComparison.OrdinalIgnoreCase));
            if (match is null)
            {
                return false;
            }

            if (deleteFileFromDisk && !string.IsNullOrWhiteSpace(match.FilePath) && File.Exists(match.FilePath))
            {
                File.Delete(match.FilePath);
            }

            doc.Entries.Remove(match);
            SaveDocumentNoLock(doc);
            return true;
        }
    }

    public IReadOnlyList<PartialRecordingCandidate> ScanPartialFiles(string? recordingDirectory)
    {
        var dir = string.IsNullOrWhiteSpace(recordingDirectory)
            ? GetDefaultRecordingDirectory()
            : recordingDirectory;

        if (!Directory.Exists(dir))
        {
            return [];
        }

        var list = new List<PartialRecordingCandidate>();
        try
        {
            foreach (var file in Directory.GetFiles(dir, "rec_*.wav.partial"))
            {
                var info = new FileInfo(file);
                var payloadBytes = Math.Max(0L, info.Length - 44L);
                // Default recording is 48 kHz mono PCM16 (96,000 bytes/sec)
                var estSeconds = Math.Round(payloadBytes / 96000.0, 1);
                list.Add(new PartialRecordingCandidate(
                    PartialPath: info.FullName,
                    FileName: info.Name,
                    SizeBytes: info.Length,
                    LastModifiedUtc: info.LastWriteTimeUtc,
                    EstimatedDurationSeconds: estSeconds));
            }
        }
        catch
        {
            // Ignore inaccessible folders gracefully
        }

        return list.OrderByDescending(p => p.LastModifiedUtc).ToList();
    }

    private RecordingIndexDocument LoadDocumentNoLock()
    {
        if (!File.Exists(_indexFilePath))
        {
            return new RecordingIndexDocument();
        }

        try
        {
            var json = File.ReadAllText(_indexFilePath, Encoding.UTF8);
            var doc = JsonSerializer.Deserialize<RecordingIndexDocument>(json, JsonOpts);
            if (doc is null || doc.SchemaVersion != AppSettings.CurrentSchemaVersion)
            {
                return new RecordingIndexDocument();
            }
            doc.Entries ??= [];
            return doc;
        }
        catch
        {
            return new RecordingIndexDocument();
        }
    }

    private void SaveDocumentNoLock(RecordingIndexDocument doc)
    {
        var dir = Path.GetDirectoryName(_indexFilePath)!;
        Directory.CreateDirectory(dir);
        var tempPath = Path.Combine(dir, $"recordings-index.{Guid.NewGuid():N}.tmp");
        var bakPath = _indexFilePath + ".bak";
        var json = JsonSerializer.Serialize(doc, JsonOpts);

        try
        {
            File.WriteAllText(tempPath, json, new UTF8Encoding(false));
            if (File.Exists(_indexFilePath))
            {
                File.Replace(tempPath, _indexFilePath, bakPath, ignoreMetadataErrors: true);
            }
            else
            {
                File.Move(tempPath, _indexFilePath);
            }
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                try { File.Delete(tempPath); } catch { }
            }
        }
    }

    private sealed class RecordingIndexDocument
    {
        [JsonPropertyName("schemaVersion")]
        public int SchemaVersion { get; set; } = AppSettings.CurrentSchemaVersion;

        [JsonPropertyName("entries")]
        public List<RecordingEntry> Entries { get; set; } = [];
    }
}
