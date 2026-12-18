using VoiceStudio.Storage;
using Xunit;

namespace VoiceStudio.Integration.Tests;

public sealed class RotatingFileLoggerTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"voicestudio_logs_{Guid.NewGuid():N}");

    [Fact]
    public void Logger_RotatesAndKeepsTotalSizeBounded()
    {
        var logger = new RotatingFileLogger(_tempDir, maxFileBytes: 4096, maxFiles: 3);
        var payload = new string('A', 200);

        for (var i = 0; i < 120; i++)
        {
            logger.Info($"entry-{i:D3}-{payload}");
        }

        var files = Directory.GetFiles(_tempDir, "voicestudio.log*");
        var totalBytes = files.Sum(f => new FileInfo(f).Length);

        Assert.InRange(files.Length, 1, 3);
        Assert.True(totalBytes <= 4096 * 3 + 512, $"Unexpected log size {totalBytes} bytes");
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
