using NAudio.Wave;
using VoiceStudio.Audio;
using VoiceStudio.Core.Contracts;
using VoiceStudio.Storage;
using Xunit;

namespace VoiceStudio.Integration.Tests;

public sealed class WavRecorderAndRecoveryTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"voicestudio_rec_{Guid.NewGuid():N}");

    [Fact]
    public async Task WavFileRecorder_WritesValid30sEquivalentWav_AndNeverOverwrites()
    {
        Directory.CreateDirectory(_tempDir);
        using var recorder = new WavFileRecorder();

        const int sampleRate = 48000;
        // Write 30 seconds of synthetic 440 Hz wet voice at 48 kHz mono (1,440,000 frames) in streaming blocks
        // Use a large internal buffer bursts with brief yields so background writer drains all 30 seconds cleanly
        var partialPath = await recorder.StartRecordingAsync(_tempDir, sampleRate, channels: 1, CancellationToken.None);
        Assert.True(File.Exists(partialPath));
        Assert.Equal(RecordState.Recording, recorder.State);

        const int blockSize = 4800; // 100 ms blocks * 300 = 30.0 seconds (V-10)
        var block = new float[blockSize];
        for (var b = 0; b < 300; b++)
        {
            for (var i = 0; i < blockSize; i++)
            {
                block[i] = 0.4f * MathF.Sin(2f * MathF.PI * 440f * ((b * blockSize) + i) / sampleRate);
            }

            recorder.WriteFrames(block);
            if (b % 20 == 19)
            {
                await Task.Delay(5); // Let background disk writer flush ring smoothly
            }
        }

        var finalWav = await recorder.FinalizeAsync(CancellationToken.None);
        Assert.NotNull(finalWav);
        Assert.True(File.Exists(finalWav));
        Assert.False(File.Exists(partialPath));
        Assert.Equal(RecordState.Idle, recorder.State);

        // Read back with NAudio WaveFileReader to verify exact RIFF header & 30.0s frame count (1,440,000 samples)
        using (var reader = new WaveFileReader(finalWav!))
        {
            Assert.Equal(sampleRate, reader.WaveFormat.SampleRate);
            Assert.Equal(1, reader.WaveFormat.Channels);
            Assert.Equal(16, reader.WaveFormat.BitsPerSample);
            Assert.Equal(300 * blockSize, reader.SampleCount);
            Assert.InRange(reader.TotalTime.TotalSeconds, 29.99, 30.01);
        }

        // Start a second recording immediately -> must generate a distinct file and NEVER overwrite first recording
        await recorder.StartRecordingAsync(_tempDir, sampleRate, channels: 1, CancellationToken.None);
        recorder.WriteFrames(block);
        var secondWav = await recorder.FinalizeAsync(CancellationToken.None);
        Assert.NotNull(secondWav);
        Assert.NotEqual(finalWav, secondWav);
        Assert.True(File.Exists(finalWav));
        Assert.True(File.Exists(secondWav));
    }

    [Fact]
    public async Task WavFileRecorder_SimulatedCrashLeavesPartial_AndSalvageRecoversValidWav()
    {
        Directory.CreateDirectory(_tempDir);
        string partialPath;

        using (var recorder = new WavFileRecorder())
        {
            partialPath = await recorder.StartRecordingAsync(_tempDir, 48000, 1, CancellationToken.None);
            var block = new float[4800];
            for (var i = 0; i < block.Length; i++)
            {
                block[i] = 0.35f * MathF.Sin(2f * MathF.PI * 330f * i / 48000f);
            }

            for (var k = 0; k < 10; k++)
            {
                recorder.WriteFrames(block);
            }

            await Task.Delay(60);
            // Simulate abrupt termination without FinalizeAsync (SYS-09 / V-10)
            recorder.AbortAndPreservePartial();
        }

        Assert.True(File.Exists(partialPath));

        var indexStore = new RecordingIndexStore(Path.Combine(_tempDir, "recordings-index.json"));
        var partials = indexStore.ScanPartialFiles(_tempDir);
        Assert.Single(partials);

        var recovered = WavFileRecorder.SalvagePartialWav(partialPath);
        Assert.NotNull(recovered);
        Assert.True(File.Exists(recovered!.FilePath));
        Assert.False(File.Exists(partialPath));

        using var reader = new WaveFileReader(recovered.FilePath);
        Assert.Equal(48000, reader.SampleCount); // 10 * 4800 frames recovered intact!
    }

    [Fact]
    public async Task WavFileRecorder_HandlesDiskFullGracefully()
    {
        Directory.CreateDirectory(_tempDir);
        long simulatedFreeBytes = 8L * 1024L * 1024L; // Only 8 MiB free (< 32 MiB preflight minimum)

        using var recorder = new WavFileRecorder(
            freeBytesProvider: _ => simulatedFreeBytes,
            minFreeDiskBytes: 16L * 1024L * 1024L);

        await Assert.ThrowsAsync<IOException>(() =>
            recorder.StartRecordingAsync(_tempDir, 48000, 1, CancellationToken.None));
        Assert.Equal(AudioErrorCode.DiskFull, recorder.LastError);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
