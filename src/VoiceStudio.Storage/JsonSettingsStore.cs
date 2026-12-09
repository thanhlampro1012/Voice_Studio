using System.Text;
using System.Text.Json;
using VoiceStudio.Core.Contracts;

namespace VoiceStudio.Storage;

public sealed record SettingsLoadOutcome(
    AppSettings Settings,
    bool LoadedFromDisk,
    bool QuarantinedCorruptFile,
    bool NewerSchemaDetected,
    bool WasClamped,
    string? WarningMessage,
    string? BackupOrQuarantinePath);

/// <summary>
/// Atomic JSON settings store matching docs/07_RELEASE.md & docs/08_CONTRACTS.md.
/// </summary>
public sealed class JsonSettingsStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public static string GetDefaultSettingsPath()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(localAppData, "VoiceStudio", "settings.json");
    }

    public SettingsLoadOutcome Load(string settingsPath)
    {
        if (string.IsNullOrWhiteSpace(settingsPath))
        {
            throw new ArgumentException("Settings path is required.", nameof(settingsPath));
        }

        if (!File.Exists(settingsPath))
        {
            return new SettingsLoadOutcome(
                AppSettings.CreateDefault(),
                false,
                false,
                false,
                false,
                null,
                null);
        }

        try
        {
            var json = File.ReadAllText(settingsPath, Encoding.UTF8);
            var parsed = JsonSerializer.Deserialize<AppSettings>(json, SerializerOptions);
            var validation = SettingsValidator.ValidateAndNormalize(parsed);

            if (validation.IsNewerSchema)
            {
                // Preserve newer schema file untouched; create a backup copy and run with safe defaults.
                var backupPath = CreateNonDestructiveBackup(settingsPath, "newer-schema");
                return new SettingsLoadOutcome(
                    AppSettings.CreateDefault(),
                    false,
                    false,
                    true,
                    false,
                    validation.Message,
                    backupPath);
            }

            if (!validation.IsValid)
            {
                var quarantinePath = QuarantineCorruptFile(settingsPath);
                return new SettingsLoadOutcome(
                    AppSettings.CreateDefault(),
                    false,
                    true,
                    false,
                    false,
                    validation.Message,
                    quarantinePath);
            }

            return new SettingsLoadOutcome(
                validation.Settings,
                true,
                false,
                false,
                validation.WasClamped,
                validation.WasClamped ? validation.Message : null,
                null);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or FormatException)
        {
            var quarantinePath = QuarantineCorruptFile(settingsPath);
            return new SettingsLoadOutcome(
                AppSettings.CreateDefault(),
                false,
                true,
                false,
                false,
                $"Corrupt settings JSON: {ex.Message}",
                quarantinePath);
        }
    }

    public void Save(string settingsPath, AppSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settingsPath))
        {
            throw new ArgumentException("Settings path is required.", nameof(settingsPath));
        }

        ArgumentNullException.ThrowIfNull(settings);

        var validation = SettingsValidator.ValidateAndNormalize(settings);
        if (!validation.IsValid)
        {
            throw new InvalidOperationException($"Cannot save invalid settings: {validation.Message}");
        }

        var directory = Path.GetDirectoryName(settingsPath)
            ?? throw new InvalidOperationException("Settings path must have a parent directory.");
        Directory.CreateDirectory(directory);

        // Do not silently overwrite a file written by a newer schema version.
        if (File.Exists(settingsPath) && TryPeekSchemaVersion(settingsPath, out var existingVersion) &&
            existingVersion > AppSettings.CurrentSchemaVersion)
        {
            throw new InvalidOperationException(
                $"Refusing to overwrite settings file with newer schemaVersion {existingVersion}.");
        }

        var tempPath = Path.Combine(directory, $"{Path.GetFileName(settingsPath)}.{Guid.NewGuid():N}.tmp");
        var backupPath = settingsPath + ".bak";
        var json = JsonSerializer.Serialize(validation.Settings, SerializerOptions);

        try
        {
            using (var fs = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(fs, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)))
            {
                writer.Write(json);
                writer.Flush();
                fs.Flush(flushToDisk: true);
            }

            if (File.Exists(settingsPath))
            {
                File.Replace(tempPath, settingsPath, backupPath, ignoreMetadataErrors: true);
            }
            else
            {
                File.Move(tempPath, settingsPath);
            }
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                try { File.Delete(tempPath); } catch { /* best-effort temp cleanup */ }
            }
        }
    }

    private static bool TryPeekSchemaVersion(string settingsPath, out int version)
    {
        version = 0;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(settingsPath, Encoding.UTF8));
            if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                doc.RootElement.TryGetProperty("schemaVersion", out var prop) &&
                prop.TryGetInt32(out version))
            {
                return true;
            }
        }
        catch
        {
            // Ignore malformed existing file when checking schemaVersion.
        }

        return false;
    }

    private static string QuarantineCorruptFile(string settingsPath)
    {
        var stamp = DateTimeOffset.UtcNow.ToString("yyyyMMdd_HHmmss");
        var quarantinePath = $"{settingsPath}.corrupt.{stamp}.bak";
        File.Move(settingsPath, quarantinePath, overwrite: true);
        return quarantinePath;
    }

    private static string CreateNonDestructiveBackup(string settingsPath, string tag)
    {
        var stamp = DateTimeOffset.UtcNow.ToString("yyyyMMdd_HHmmss");
        var backupPath = $"{settingsPath}.{tag}.{stamp}.bak";
        File.Copy(settingsPath, backupPath, overwrite: true);
        return backupPath;
    }
}
