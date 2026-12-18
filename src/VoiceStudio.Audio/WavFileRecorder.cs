using System.Buffers.Binary;
using VoiceStudio.Core.Audio;
using VoiceStudio.Core.Contracts;
using VoiceStudio.Core.Diagnostics;
using VoiceStudio.Core.Interfaces;

namespace VoiceStudio.Audio;

/// <summary>
/// Crash-safe streaming RIFF/WAVE PCM16 recorder with bounded lock-free queue, disk-full protection,
/// classic 2 GiB WAV ceiling stop, and .wav.partial crash-salvage recovery (F-V06, V10, V-10, SYS-09).
/// </summary>
public sealed class WavFileRecorder : IRecorder
{
    public const long MaxClassicWavDataBytes = 1900L * 1024L * 1024L; // Stop safely before 2 GiB classic RIFF limit
    public const long DefaultMinFreeDiskBytes = 16L * 1024L * 1024L;  // 16 MiB safety reserve

    private readonly Func<string, long> _freeBytesProvider;
    private readonly long _minFreeDiskBytes;
    private readonly object _lifecycleLock = new();

    private SpscFloatRingBuffer? _ring;
    private FileStream? _fileStream;
    private Thread? _writerThread;
    private AutoResetEvent? _dataSignal;
    private volatile bool _stopWriterRequested;

    private int _sampleRate = 48000;
    private int _channels = 1;
    private long _pcmDataBytesWritten;
    private string? _activePartialPath;
    private volatile RecordState _state = RecordState.Idle;
    private volatile AudioErrorCode _lastError = AudioErrorCode.None;
    private volatile string? _lastErrorMessage;
    private bool _disposed;

    public WavFileRecorder(
        Func<string, long>? freeBytesProvider = null,
        long minFreeDiskBytes = DefaultMinFreeDiskBytes)
    {
        _freeBytesProvider = freeBytesProvider ?? GetDriveFreeBytes;
        _minFreeDiskBytes = Math.Max(65536L, minFreeDiskBytes);
    }

    public RecordState State => _state;
    public string? ActivePartialPath => _activePartialPath;

    public TimeSpan RecordedDuration
    {
        get
        {
            var bytesPerSec = Math.Max(1, _sampleRate * _channels * 2);
            var bytes = Interlocked.Read(ref _pcmDataBytesWritten);
            return TimeSpan.FromSeconds(bytes / (double)bytesPerSec);
        }
    }

    public AudioErrorCode LastError => _lastError;
    public string? LastErrorMessage => _lastErrorMessage;

    public Task<string> StartRecordingAsync(
        string targetDirectory,
        int sampleRate,
        int channels,
        CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(targetDirectory))
        {
            throw new ArgumentException("Target directory is required.", nameof(targetDirectory));
        }

        lock (_lifecycleLock)
        {
            if (_state is RecordState.Recording or RecordState.Finalizing)
            {
                throw new InvalidOperationException("Recorder is already active.");
            }

            try
            {
                Directory.CreateDirectory(targetDirectory);
            }
            catch (Exception ex)
            {
                _state = RecordState.Error;
                _lastError = AudioErrorCode.DiskFull;
                _lastErrorMessage = $"Không thể tạo thư mục lưu bản thu: {ex.Message}";
                throw;
            }

            var freeBytes = _freeBytesProvider(targetDirectory);
            if (freeBytes < _minFreeDiskBytes * 2)
            {
                _state = RecordState.Error;
                _lastError = AudioErrorCode.DiskFull;
                _lastErrorMessage = "Ổ đĩa không đủ dung lượng trống để bắt đầu ghi âm.";
                throw new IOException(_lastErrorMessage);
            }

            _sampleRate = Math.Clamp(sampleRate, 8000, 192000);
            _channels = Math.Clamp(channels, 1, 2);
            Interlocked.Exchange(ref _pcmDataBytesWritten, 0);
            _lastError = AudioErrorCode.None;
            _lastErrorMessage = null;

            // Never overwrite existing file: rec_yyyyMMdd_HHmmss_<random>.wav.partial
            string partialPath;
            do
            {
                var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                var rand = Guid.NewGuid().ToString("N")[..6];
                partialPath = Path.Combine(targetDirectory, $"rec_{stamp}_{rand}.wav.partial");
            } while (File.Exists(partialPath) || File.Exists(partialPath[..^".partial".Length]));

            _fileStream = new FileStream(partialPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read, bufferSize: 32768);
            WriteWavHeader(_fileStream, _sampleRate, _channels, dataBytes: 0);
            _fileStream.Flush(flushToDisk: true);

            _activePartialPath = partialPath;
            // ~5 seconds shock-absorber ring buffer so audio callback never blocks on disk spikes
            _ring = new SpscFloatRingBuffer(Math.Max(65536, _sampleRate * _channels * 5));
            _dataSignal = new AutoResetEvent(false);
            _stopWriterRequested = false;
            _state = RecordState.Recording;

            _writerThread = new Thread(() => RunWriterLoop(targetDirectory))
            {
                Name = "VoiceStudio.WavWriter",
                IsBackground = true
            };
            _writerThread.Start();

            return Task.FromResult(partialPath);
        }
    }

    /// <summary>
    /// Real-time audio thread entry point: ZERO allocations, ZERO disk I/O, ZERO blocking locks.
    /// </summary>
    public void WriteFrames(ReadOnlySpan<float> interleavedSamples)
    {
        if (_state != RecordState.Recording || interleavedSamples.IsEmpty)
        {
            return;
        }

        var ring = _ring;
        if (ring is null)
        {
            return;
        }

        ring.Write(interleavedSamples);
        _dataSignal?.Set();
    }

    public Task<string?> FinalizeAsync(CancellationToken cancellationToken)
    {
        string? partialPath;
        Thread? writer;

        lock (_lifecycleLock)
        {
            if (_state is not (RecordState.Recording or RecordState.Error) || _fileStream is null)
            {
                return Task.FromResult<string?>(null);
            }

            _state = RecordState.Finalizing;
            _stopWriterRequested = true;
            _dataSignal?.Set();
            writer = _writerThread;
            partialPath = _activePartialPath;
        }

        if (writer is not null && writer.IsAlive)
        {
            writer.Join(TimeSpan.FromSeconds(5));
        }

        lock (_lifecycleLock)
        {
            try
            {
                var fs = _fileStream;
                if (fs is null || string.IsNullOrWhiteSpace(partialPath))
                {
                    _state = RecordState.Idle;
                    return Task.FromResult<string?>(null);
                }

                var finalDataBytes = (int)Math.Min(int.MaxValue - 44, Interlocked.Read(ref _pcmDataBytesWritten));
                PatchWavHeaderSizes(fs, finalDataBytes);
                fs.Flush(flushToDisk: true);
                fs.Dispose();
                _fileStream = null;

                var finalWavPath = partialPath.EndsWith(".partial", StringComparison.OrdinalIgnoreCase)
                    ? partialPath[..^".partial".Length]
                    : partialPath + ".wav";

                if (File.Exists(finalWavPath))
                {
                    var dir = Path.GetDirectoryName(finalWavPath)!;
                    var stem = Path.GetFileNameWithoutExtension(finalWavPath);
                    finalWavPath = Path.Combine(dir, $"{stem}_{Guid.NewGuid().ToString("N")[..4]}.wav");
                }

                File.Move(partialPath, finalWavPath);
                _activePartialPath = null;
                CleanupWorkerHandlesNoLock();
                _state = _lastError == AudioErrorCode.None ? RecordState.Idle : RecordState.Error;
                return Task.FromResult<string?>(finalWavPath);
            }
            catch (Exception ex)
            {
                _lastError = AudioErrorCode.DiskFull;
                _lastErrorMessage = $"Lỗi hoàn tất file WAV: {ex.Message}";
                CleanupWorkerHandlesNoLock();
                _state = RecordState.Error;
                return Task.FromResult<string?>(null);
            }
        }
    }

    public void AbortAndPreservePartial()
    {
        Thread? writer;
        lock (_lifecycleLock)
        {
            _stopWriterRequested = true;
            _dataSignal?.Set();
            writer = _writerThread;
        }

        if (writer is not null && writer.IsAlive)
        {
            writer.Join(TimeSpan.FromSeconds(2));
        }

        lock (_lifecycleLock)
        {
            SafeGuard.TryHardwareStop(() => _fileStream?.Flush(flushToDisk: true), context: "WavPartialFlush");
            SafeGuard.TryDispose(_fileStream, context: "WavPartialStream");
            _fileStream = null;
            CleanupWorkerHandlesNoLock();
            _state = RecordState.Idle;
        }
    }

    /// <summary>
    /// Salvages an unfinalized .wav.partial file left behind by an unexpected crash or power loss (V-10, SYS-09).
    /// Validates header, aligns frame boundary, patches exact RIFF/data sizes, and renames to _recovered.wav.
    /// </summary>
    public static RecordingEntry? SalvagePartialWav(string partialPath)
    {
        if (string.IsNullOrWhiteSpace(partialPath) || !File.Exists(partialPath))
        {
            return null;
        }

        using var fs = new FileStream(partialPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        if (fs.Length <= 44)
        {
            return null;
        }

        Span<byte> header = stackalloc byte[44];
        fs.ReadExactly(header);

        if (!header[..4].SequenceEqual("RIFF"u8) ||
            !header.Slice(8, 4).SequenceEqual("WAVE"u8) ||
            !header.Slice(12, 4).SequenceEqual("fmt "u8) ||
            !header.Slice(36, 4).SequenceEqual("data"u8))
        {
            return null;
        }

        var audioFormat = BinaryPrimitives.ReadInt16LittleEndian(header.Slice(20, 2));
        var channels = BinaryPrimitives.ReadInt16LittleEndian(header.Slice(22, 2));
        var sampleRate = BinaryPrimitives.ReadInt32LittleEndian(header.Slice(24, 4));
        var bitsPerSample = BinaryPrimitives.ReadInt16LittleEndian(header.Slice(34, 2));

        if (audioFormat != 1 || channels is < 1 or > 2 || bitsPerSample != 16 || sampleRate is < 8000 or > 192000)
        {
            return null;
        }

        var frameAlign = channels * 2;
        var rawPayloadBytes = fs.Length - 44L;
        var alignedPayloadBytes = (rawPayloadBytes / frameAlign) * frameAlign;
        if (alignedPayloadBytes <= 0 || alignedPayloadBytes > MaxClassicWavDataBytes)
        {
            return null;
        }

        if (alignedPayloadBytes != rawPayloadBytes)
        {
            fs.SetLength(44L + alignedPayloadBytes);
        }

        PatchWavHeaderSizes(fs, (int)alignedPayloadBytes);
        fs.Flush(flushToDisk: true);
        fs.Close();

        var baseWithoutPartial = partialPath.EndsWith(".wav.partial", StringComparison.OrdinalIgnoreCase)
            ? partialPath[..^".wav.partial".Length]
            : Path.ChangeExtension(partialPath, null);

        var recoveredPath = $"{baseWithoutPartial}_recovered.wav";
        if (File.Exists(recoveredPath))
        {
            recoveredPath = $"{baseWithoutPartial}_recovered_{Guid.NewGuid().ToString("N")[..4]}.wav";
        }

        File.Move(partialPath, recoveredPath);
        var info = new FileInfo(recoveredPath);
        var durationSec = alignedPayloadBytes / (double)(sampleRate * frameAlign);

        return new RecordingEntry
        {
            Id = Guid.NewGuid().ToString("D"),
            FilePath = recoveredPath,
            FileName = info.Name,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            DurationSeconds = Math.Round(durationSec, 2),
            SizeBytes = info.Length,
            SampleRate = sampleRate,
            Channels = channels
        };
    }

    public static bool DiscardPartialWav(string partialPath)
    {
        if (string.IsNullOrWhiteSpace(partialPath) || !File.Exists(partialPath))
        {
            return false;
        }

        File.Delete(partialPath);
        return true;
    }

    private void RunWriterLoop(string targetDirectory)
    {
        var floatChunk = new float[4096];
        var pcmBytes = new byte[floatChunk.Length * 2];
        var blocksSinceHeaderSync = 0;

        while (true)
        {
            var ring = _ring;
            var fs = _fileStream;
            if (ring is null || fs is null)
            {
                break;
            }

            var avail = ring.AvailableToRead;
            if (avail <= 0)
            {
                if (_stopWriterRequested)
                {
                    break;
                }

                _dataSignal?.WaitOne(25);
                continue;
            }

            var toRead = Math.Min(avail, floatChunk.Length);
            var readCount = ring.Read(floatChunk.AsSpan(0, toRead));
            if (readCount <= 0)
            {
                continue;
            }

            var byteCount = PcmFormatConverter.ConvertFloatToPcm16Bytes(floatChunk.AsSpan(0, readCount), pcmBytes);

            try
            {
                var currentBytes = Interlocked.Read(ref _pcmDataBytesWritten);
                if (currentBytes + byteCount >= MaxClassicWavDataBytes)
                {
                    // Reached classic 2 GiB safety ceiling -> stop accepting new frames cleanly
                    _stopWriterRequested = true;
                    break;
                }

                blocksSinceHeaderSync++;
                if (blocksSinceHeaderSync >= 24) // ~every 2 seconds check free disk space & checkpoint header
                {
                    blocksSinceHeaderSync = 0;
                    if (_freeBytesProvider(targetDirectory) < _minFreeDiskBytes)
                    {
                        _lastError = AudioErrorCode.DiskFull;
                        _lastErrorMessage = "Ổ đĩa sắp đầy! Bản thu đã tự động dừng và lưu an toàn phần đã ghi.";
                        _state = RecordState.Error;
                        _stopWriterRequested = true;
                        break;
                    }
                }

                fs.Write(pcmBytes, 0, byteCount);
                var newTotal = Interlocked.Add(ref _pcmDataBytesWritten, byteCount);

                if (blocksSinceHeaderSync == 0)
                {
                    PatchWavHeaderSizes(fs, (int)Math.Min(int.MaxValue - 44, newTotal));
                    fs.Seek(0, SeekOrigin.End);
                    fs.Flush();
                }
            }
            catch (IOException ex)
            {
                _lastError = AudioErrorCode.DiskFull;
                _lastErrorMessage = $"Lỗi ghi ổ đĩa (có thể đầy dung lượng): {ex.Message}";
                _state = RecordState.Error;
                _stopWriterRequested = true;
                break;
            }
        }
    }

    private void CleanupWorkerHandlesNoLock()
    {
        _ring?.Clear();
        _ring = null;
        _dataSignal?.Dispose();
        _dataSignal = null;
        _writerThread = null;
    }

    private static void WriteWavHeader(Stream stream, int sampleRate, int channels, int dataBytes)
    {
        Span<byte> header = stackalloc byte[44];
        var blockAlign = (short)(channels * 2);
        var byteRate = sampleRate * blockAlign;

        "RIFF"u8.CopyTo(header[..4]);
        BinaryPrimitives.WriteInt32LittleEndian(header.Slice(4, 4), 36 + dataBytes);
        "WAVE"u8.CopyTo(header.Slice(8, 4));
        "fmt "u8.CopyTo(header.Slice(12, 4));
        BinaryPrimitives.WriteInt32LittleEndian(header.Slice(16, 4), 16);
        BinaryPrimitives.WriteInt16LittleEndian(header.Slice(20, 2), 1); // PCM
        BinaryPrimitives.WriteInt16LittleEndian(header.Slice(22, 2), (short)channels);
        BinaryPrimitives.WriteInt32LittleEndian(header.Slice(24, 4), sampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(header.Slice(28, 4), byteRate);
        BinaryPrimitives.WriteInt16LittleEndian(header.Slice(32, 2), blockAlign);
        BinaryPrimitives.WriteInt16LittleEndian(header.Slice(34, 2), 16);
        "data"u8.CopyTo(header.Slice(36, 4));
        BinaryPrimitives.WriteInt32LittleEndian(header.Slice(40, 4), dataBytes);

        stream.Seek(0, SeekOrigin.Begin);
        stream.Write(header);
    }

    private static void PatchWavHeaderSizes(Stream stream, int dataBytes)
    {
        Span<byte> lenBuf = stackalloc byte[4];
        stream.Seek(4, SeekOrigin.Begin);
        BinaryPrimitives.WriteInt32LittleEndian(lenBuf, 36 + dataBytes);
        stream.Write(lenBuf);

        stream.Seek(40, SeekOrigin.Begin);
        BinaryPrimitives.WriteInt32LittleEndian(lenBuf, dataBytes);
        stream.Write(lenBuf);
    }

    private static long GetDriveFreeBytes(string directoryPath)
    {
        try
        {
            var full = Path.GetFullPath(directoryPath);
            var root = Path.GetPathRoot(full);
            if (!string.IsNullOrWhiteSpace(root))
            {
                var drive = new DriveInfo(root);
                if (drive.IsReady)
                {
                    return drive.AvailableFreeSpace;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
        }

        return long.MaxValue;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        AbortAndPreservePartial();
    }
}
