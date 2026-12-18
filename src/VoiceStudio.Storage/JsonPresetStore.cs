using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using VoiceStudio.Core.Contracts;
using VoiceStudio.Core.Interfaces;
using VoiceStudio.Core.Presets;

namespace VoiceStudio.Storage;

/// <summary>
/// Atomic, validated user preset store (docs/08_CONTRACTS.md & V-14).
/// - User preset IDs are strictly canonical UUIDs (file name = {guid}.json, never derived from user preset Name -> zero path traversal).
/// - Name max 64 chars (supports full Vietnamese Unicode).
/// - Import capped at 256 KiB and max 100 user presets; rejects NaN/Infinity/newer schemaVersion.
/// - Factory presets are read-only and cannot be overwritten or deleted.
/// </summary>
public sealed class JsonPresetStore : IPresetStore
{
    public const int MaxImportBytes = 256 * 1024; // 256 KiB
    public const int MaxUserPresets = 100;
    public const int MaxPresetNameLength = 64;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.Strict,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private readonly string _presetsDirectory;
    private readonly IAppLogger? _logger;

    public JsonPresetStore(string? presetsDirectory = null, IAppLogger? logger = null)
    {
        _presetsDirectory = string.IsNullOrWhiteSpace(presetsDirectory)
            ? GetDefaultPresetsDirectory()
            : presetsDirectory;
        _logger = logger;
    }

    public static string GetDefaultPresetsDirectory()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(localAppData, "VoiceStudio", "presets");
    }

    public IReadOnlyList<PresetDefinition> LoadAll()
    {
        var list = new List<PresetDefinition>(FactoryPresets.GetAll());
        if (!Directory.Exists(_presetsDirectory))
        {
            return list;
        }

        var files = Directory.GetFiles(_presetsDirectory, "*.json")
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase);

        foreach (var file in files)
        {
            if (list.Count - 6 >= MaxUserPresets)
            {
                break;
            }

            try
            {
                var info = new FileInfo(file);
                if (info.Length <= 0 || info.Length > MaxImportBytes)
                {
                    _logger?.Warn($"Skipping oversized/empty preset file: {info.Name}");
                    continue;
                }

                var json = File.ReadAllText(file, Encoding.UTF8);
                var preset = ParseAndValidatePresetJson(json, requireUuid: true);
                list.Add(preset);
            }
            catch (Exception ex)
            {
                _logger?.Warn($"Quarantining invalid preset file '{Path.GetFileName(file)}': {ex.Message}");
                TryQuarantineInvalidPreset(file);
            }
        }

        return list;
    }

    public void SaveUserPreset(PresetDefinition preset)
    {
        ArgumentNullException.ThrowIfNull(preset);

        if (preset.IsFactory || FactoryPresets.IsFactoryId(preset.Id))
        {
            throw new InvalidOperationException("Factory presets are read-only and cannot be modified.");
        }

        var cleanId = NormalizeOrCreateUuid(preset.Id);
        var cleanName = ValidateAndTrimName(preset.Name);
        var cleanDesc = string.IsNullOrWhiteSpace(preset.Description)
            ? "Preset người dùng"
            : preset.Description.Trim();
        if (cleanDesc.Length > 160)
        {
            cleanDesc = cleanDesc[..160];
        }

        var validatedVoice = ValidateVoiceOrThrow(preset.Voice);

        Directory.CreateDirectory(_presetsDirectory);
        var targetPath = Path.Combine(_presetsDirectory, $"{cleanId}.json");

        if (!File.Exists(targetPath))
        {
            var existingCount = Directory.GetFiles(_presetsDirectory, "*.json").Length;
            if (existingCount >= MaxUserPresets)
            {
                throw new InvalidOperationException($"Đã đạt giới hạn tối đa {MaxUserPresets} preset người dùng.");
            }
        }

        var doc = new PresetDocument
        {
            SchemaVersion = AppSettings.CurrentSchemaVersion,
            Id = cleanId,
            Name = cleanName,
            Description = cleanDesc,
            Voice = validatedVoice
        };

        var json = JsonSerializer.Serialize(doc, JsonOpts);
        AtomicWriteUtf8(targetPath, json);
    }

    public bool DeleteUserPreset(string id)
    {
        if (string.IsNullOrWhiteSpace(id) || FactoryPresets.IsFactoryId(id))
        {
            return false;
        }

        if (!Guid.TryParse(id.Trim(), out var guid))
        {
            return false;
        }

        var targetPath = Path.Combine(_presetsDirectory, $"{guid:D}.json");
        if (!File.Exists(targetPath))
        {
            return false;
        }

        File.Delete(targetPath);
        var bak = targetPath + ".bak";
        if (File.Exists(bak))
        {
            try { File.Delete(bak); } catch { }
        }
        return true;
    }

    public PresetDefinition ImportPresetFromJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new InvalidDataException("Nội dung JSON preset trống.");
        }

        var byteCount = Encoding.UTF8.GetByteCount(json);
        if (byteCount > MaxImportBytes)
        {
            throw new InvalidDataException($"File preset vượt quá giới hạn 256 KiB ({byteCount} bytes).");
        }

        // Always assign a fresh UUID on import if the file lacks one or collides with factory IDs
        var parsed = ParseAndValidatePresetJson(json, requireUuid: false);
        var imported = new PresetDefinition(
            Id: Guid.NewGuid().ToString("D"),
            Name: parsed.Name,
            Description: parsed.Description,
            IsFactory: false,
            Voice: parsed.Voice);

        SaveUserPreset(imported);
        return imported;
    }

    public string ExportPresetToJson(PresetDefinition preset)
    {
        ArgumentNullException.ThrowIfNull(preset);
        var validatedVoice = ValidateVoiceOrThrow(preset.Voice);
        var doc = new PresetDocument
        {
            SchemaVersion = AppSettings.CurrentSchemaVersion,
            Id = Guid.TryParse(preset.Id, out var g) ? g.ToString("D") : Guid.NewGuid().ToString("D"),
            Name = ValidateAndTrimName(preset.Name),
            Description = preset.Description ?? string.Empty,
            Voice = validatedVoice
        };
        return JsonSerializer.Serialize(doc, JsonOpts);
    }

    private static PresetDefinition ParseAndValidatePresetJson(string json, bool requireUuid)
    {
        var doc = JsonSerializer.Deserialize<PresetDocument>(json, JsonOpts)
            ?? throw new InvalidDataException("Không thể đọc cấu trúc JSON preset.");

        if (doc.SchemaVersion != AppSettings.CurrentSchemaVersion)
        {
            throw new InvalidDataException($"Phiên bản schema preset ({doc.SchemaVersion}) không tương thích.");
        }

        string id;
        if (requireUuid)
        {
            if (!Guid.TryParse(doc.Id, out var guid))
            {
                throw new InvalidDataException("Preset ID không phải UUID hợp lệ.");
            }
            id = guid.ToString("D");
        }
        else
        {
            id = Guid.TryParse(doc.Id, out var guid) ? guid.ToString("D") : Guid.NewGuid().ToString("D");
        }

        var name = ValidateAndTrimName(doc.Name);
        var voice = ValidateVoiceOrThrow(doc.Voice);
        var desc = string.IsNullOrWhiteSpace(doc.Description) ? "Preset người dùng" : doc.Description.Trim();
        if (desc.Length > 160) desc = desc[..160];

        return new PresetDefinition(id, name, desc, IsFactory: false, voice);
    }

    private static VoiceSettings ValidateVoiceOrThrow(VoiceSettings? voice)
    {
        if (voice is null)
        {
            throw new InvalidDataException("Preset thiếu cấu hình thông số giọng (voice).");
        }

        var wrapper = AppSettings.CreateDefault();
        wrapper.Voice = voice.Clone();
        var check = SettingsValidator.ValidateAndNormalize(wrapper);
        if (!check.IsValid)
        {
            throw new InvalidDataException($"Thông số preset không hợp lệ: {check.Message}");
        }

        return check.Settings.Voice;
    }

    private static string ValidateAndTrimName(string? rawName)
    {
        if (string.IsNullOrWhiteSpace(rawName))
        {
            throw new InvalidDataException("Tên preset không được để trống.");
        }

        // Strip control chars while preserving full Vietnamese diacritics & spaces
        var sb = new StringBuilder(rawName.Length);
        foreach (var ch in rawName.Trim())
        {
            if (!char.IsControl(ch))
            {
                sb.Append(ch);
            }
        }

        var cleaned = sb.ToString().Trim();
        if (cleaned.Length == 0)
        {
            throw new InvalidDataException("Tên preset không hợp lệ.");
        }

        return cleaned.Length > MaxPresetNameLength
            ? cleaned[..MaxPresetNameLength].Trim()
            : cleaned;
    }

    private static string NormalizeOrCreateUuid(string? id) =>
        Guid.TryParse(id?.Trim(), out var guid) ? guid.ToString("D") : Guid.NewGuid().ToString("D");

    private static void AtomicWriteUtf8(string targetPath, string content)
    {
        var dir = Path.GetDirectoryName(targetPath)!;
        var tempPath = Path.Combine(dir, $"{Path.GetFileName(targetPath)}.{Guid.NewGuid():N}.tmp");
        var bakPath = targetPath + ".bak";

        try
        {
            using (var fs = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(fs, new UTF8Encoding(false)))
            {
                writer.Write(content);
                writer.Flush();
                fs.Flush(flushToDisk: true);
            }

            if (File.Exists(targetPath))
            {
                File.Replace(tempPath, targetPath, bakPath, ignoreMetadataErrors: true);
            }
            else
            {
                File.Move(tempPath, targetPath);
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

    private static void TryQuarantineInvalidPreset(string filePath)
    {
        try
        {
            var qPath = $"{filePath}.corrupt.{DateTimeOffset.UtcNow:yyyyMMdd_HHmmss}.bak";
            File.Move(filePath, qPath, overwrite: true);
        }
        catch
        {
            // Ignore quarantine failure on locked read-only files
        }
    }

    private sealed class PresetDocument
    {
        [JsonPropertyName("schemaVersion")]
        public int SchemaVersion { get; set; } = AppSettings.CurrentSchemaVersion;

        [JsonPropertyName("id")]
        public string Id { get; set; } = string.Empty;

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("description")]
        public string Description { get; set; } = string.Empty;

        [JsonPropertyName("voice")]
        public VoiceSettings? Voice { get; set; }
    }
}
