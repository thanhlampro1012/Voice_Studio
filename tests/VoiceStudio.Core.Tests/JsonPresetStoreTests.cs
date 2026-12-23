using VoiceStudio.Core.Contracts;
using VoiceStudio.Core.Presets;
using VoiceStudio.Storage;
using Xunit;

namespace VoiceStudio.Core.Tests;

public sealed class JsonPresetStoreTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"voicestudio_presets_{Guid.NewGuid():N}");

    [Fact]
    public void SaveLoadDelete_SupportsVietnameseNames_AndPreventsPathTraversal()
    {
        var store = new JsonPresetStore(_tempDir);

        // Attempt path traversal inside preset Name
        var userVoice = FactoryPresets.GetByIdOrClean(FactoryPresets.KaraokeId).Voice;
        userVoice.ReverbWet = 0.28;

        var savedId = Guid.NewGuid().ToString("D");
        var preset = new PresetDefinition(
            Id: savedId,
            Name: "../../Giọng Hát Phòng Thu Ấm Áp/..\\evil",
            Description: "Preset tiếng Việt có dấu",
            IsFactory: false,
            Voice: userVoice);

        store.SaveUserPreset(preset);

        // Verify ONLY {uuid}.json exists inside _tempDir (zero files written outside _tempDir)
        var files = Directory.GetFiles(_tempDir, "*.json");
        Assert.Single(files);
        Assert.Equal($"{savedId}.json", Path.GetFileName(files[0]));

        // Reload via fresh store instance (simulates app restart V-14)
        var freshStore = new JsonPresetStore(_tempDir);
        var all = freshStore.LoadAll();
        Assert.Equal(FactoryPresets.GetAll().Count + 1, all.Count);

        var loadedUser = Assert.Single(all, p => !p.IsFactory);
        Assert.Contains("Giọng Hát Phòng Thu Ấm Áp", loadedUser.Name, StringComparison.Ordinal);
        Assert.Equal(0.28, loadedUser.Voice.ReverbWet, 3);

        // Factory presets cannot be deleted or overwritten
        Assert.False(freshStore.DeleteUserPreset(FactoryPresets.CleanId));
        Assert.Throws<InvalidOperationException>(() =>
            freshStore.SaveUserPreset(FactoryPresets.GetByIdOrClean(FactoryPresets.CleanId)));

        // Delete user preset succeeds
        Assert.True(freshStore.DeleteUserPreset(savedId));
        Assert.Equal(FactoryPresets.GetAll().Count, freshStore.LoadAll().Count);
    }

    [Fact]
    public void Import_RejectsOversized_NaN_NewerSchema_AndQuarantinesCorruptFiles()
    {
        Directory.CreateDirectory(_tempDir);
        var store = new JsonPresetStore(_tempDir);

        // 1. Oversized > 256 KiB rejected
        var hugeJson = "{\"schemaVersion\":1,\"name\":\"" + new string('X', 300_000) + "\"}";
        Assert.Throws<InvalidDataException>(() => store.ImportPresetFromJson(hugeJson));

        // 2. Newer schemaVersion rejected
        const string newerJson = """
        {
          "schemaVersion": 99,
          "name": "Future Preset",
          "voice": { "inputGainDb": 0 }
        }
        """;
        Assert.Throws<InvalidDataException>(() => store.ImportPresetFromJson(newerJson));

        // 3. NaN rejected
        const string nanJson = """
        {
          "schemaVersion": 1,
          "name": "Bad NaN",
          "voice": { "inputGainDb": "NaN" }
        }
        """;
        Assert.ThrowsAny<Exception>(() => store.ImportPresetFromJson(nanJson));

        // 4. Corrupt file on disk does not crash LoadAll() and gets quarantined
        var badFile = Path.Combine(_tempDir, $"{Guid.NewGuid():D}.json");
        File.WriteAllText(badFile, "{ broken json");
        var loaded = store.LoadAll();
        Assert.Equal(FactoryPresets.GetAll().Count, loaded.Count);
        Assert.False(File.Exists(badFile));
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
