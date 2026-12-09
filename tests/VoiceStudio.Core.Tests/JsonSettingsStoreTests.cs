using VoiceStudio.Core.Contracts;
using VoiceStudio.Storage;
using Xunit;

namespace VoiceStudio.Core.Tests;

public sealed class JsonSettingsStoreTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"voicestudio_settings_{Guid.NewGuid():N}");

    [Fact]
    public void SaveAndLoad_RoundTripsAtomically_AndCreatesBackup()
    {
        Directory.CreateDirectory(_tempDir);
        var path = Path.Combine(_tempDir, "settings.json");
        var store = new JsonSettingsStore();

        var first = AppSettings.CreateDefault();
        first.PresetId = "factory-deep";
        store.Save(path, first);

        var second = AppSettings.CreateDefault();
        second.PresetId = "factory-bright";
        store.Save(path, second);

        var loaded = store.Load(path);
        Assert.True(loaded.LoadedFromDisk);
        Assert.Equal("factory-bright", loaded.Settings.PresetId);
        Assert.True(File.Exists(path + ".bak"));
    }

    [Fact]
    public void Load_QuarantinesCorruptJson_AndPreservesNewerSchema()
    {
        Directory.CreateDirectory(_tempDir);
        var corruptPath = Path.Combine(_tempDir, "corrupt.json");
        File.WriteAllText(corruptPath, "{ invalid json !!!");

        var store = new JsonSettingsStore();
        var corruptOutcome = store.Load(corruptPath);

        Assert.False(corruptOutcome.LoadedFromDisk);
        Assert.True(corruptOutcome.QuarantinedCorruptFile);
        Assert.NotNull(corruptOutcome.BackupOrQuarantinePath);
        Assert.True(File.Exists(corruptOutcome.BackupOrQuarantinePath));

        var newerPath = Path.Combine(_tempDir, "newer.json");
        File.WriteAllText(newerPath, """{"schemaVersion": 99, "theme": "dark"}""");
        var newerOutcome = store.Load(newerPath);

        Assert.False(newerOutcome.LoadedFromDisk);
        Assert.True(newerOutcome.NewerSchemaDetected);
        Assert.True(File.Exists(newerPath)); // Original newer schema file must remain untouched
        Assert.Throws<InvalidOperationException>(() => store.Save(newerPath, AppSettings.CreateDefault()));
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
