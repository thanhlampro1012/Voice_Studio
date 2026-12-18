using System.Runtime.InteropServices;
using NAudio.Wave;
using VoiceStudio.Core.Audio;
using VoiceStudio.Core.Contracts;
using VoiceStudio.Core.Diagnostics;
using VoiceStudio.Core.Interfaces;

namespace VoiceStudio.Audio;

/// <summary>
/// Streaming local WAV/MP3 Karaoke backing track decoder & seekable 48 kHz mono source (F-V07, V12, V-11).
/// - Validates file headers safely (does NOT trust extension alone).
/// - Streams chunks on a background thread into a bounded 5-second ring buffer (no full-file RAM decode).
/// - Seek flushes ONLY the backing ring without interrupting live microphone voice.
/// </summary>
public sealed class KaraokeBackingEngine : IAuxiliaryAudioSource, IDisposable
{
    public const int TargetSampleRate = 48000;
    public const long MaxTrackFileBytes = 512L * 1024L * 1024L; // 512 MiB guard

    private readonly object _streamLock = new();
    private SpscFloatRingBuffer? _backingRing; // Allocated lazily only while a Karaoke track is loaded!
    private readonly IAppLogger? _logger;

    private WaveStream? _waveStream;
    private AudioFormatInfo? _sourceFormat;
    private Thread? _decoderThread;
    private AutoResetEvent? _decodeSignal;
    private CancellationTokenSource? _decoderCts;

    private volatile bool _isPlaying;
    private volatile bool _pendingSeek;
    private long _pendingSeekTargetByte;
    private long _playedFrames48k;
    private long _seekBaseFrames48k;
    private bool _disposed;

    public KaraokeBackingEngine(IAppLogger? logger = null)
    {
        _logger = logger;
    }

    public event EventHandler? TrackEnded;

    public bool IsLoaded { get; private set; }
    public bool IsPlaying => _isPlaying;
    public bool IsActive => IsLoaded && _isPlaying;
    public string? LoadedTrackTitle { get; private set; }
    public string? LoadedFilePath { get; private set; }
    public TimeSpan TotalDuration { get; private set; }
    public AudioErrorCode LastError { get; private set; } = AudioErrorCode.None;
    public string? LastErrorMessage { get; private set; }

    public TimeSpan CurrentPosition
    {
        get
        {
            if (!IsLoaded)
            {
                return TimeSpan.Zero;
            }

            var frames = Interlocked.Read(ref _seekBaseFrames48k) + Interlocked.Read(ref _playedFrames48k);
            var pos = TimeSpan.FromSeconds(frames / (double)TargetSampleRate);
            return pos > TotalDuration ? TotalDuration : pos;
        }
    }

    public bool TryLoadTrack(string filePath, out string errorMessage)
    {
        Unload();

        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            LastError = AudioErrorCode.DecodeError;
            LastErrorMessage = errorMessage = "Không tìm thấy tệp nhạc nền đã chọn.";
            return false;
        }

        try
        {
            var info = new FileInfo(filePath);
            if (info.Length < 44 || info.Length > MaxTrackFileBytes)
            {
                LastError = AudioErrorCode.DecodeError;
                LastErrorMessage = errorMessage = "Kích thước tệp nhạc không hợp lệ hoặc vượt quá 512 MiB.";
                return false;
            }

            var stream = OpenValidatedWaveStream(filePath);
            var formatInfo = WasapiFormatHelper.TryConvertWaveFormat(stream.WaveFormat);
            if (!WasapiFormatHelper.IsSupportedPcmOrFloat(formatInfo) || stream.TotalTime <= TimeSpan.Zero)
            {
                stream.Dispose();
                LastError = AudioErrorCode.DecodeError;
                LastErrorMessage = errorMessage = "Định dạng âm thanh trong tệp không được hỗ trợ.";
                return false;
            }

            lock (_streamLock)
            {
                _waveStream = stream;
                _sourceFormat = formatInfo;
                LoadedFilePath = filePath;
                LoadedTrackTitle = Path.GetFileNameWithoutExtension(filePath);
                TotalDuration = stream.TotalTime;
                IsLoaded = true;
                _isPlaying = false;
                _backingRing = new SpscFloatRingBuffer(TargetSampleRate * 5);
                Interlocked.Exchange(ref _playedFrames48k, 0);
                Interlocked.Exchange(ref _seekBaseFrames48k, 0);
                LastError = AudioErrorCode.None;
                LastErrorMessage = null;

                _decodeSignal = new AutoResetEvent(true);
                _decoderCts = new CancellationTokenSource();
                _decoderThread = new Thread(() => RunDecodeWorker(_decoderCts.Token))
                {
                    Name = "VoiceStudio.BackingDecoder",
                    IsBackground = true
                };
                _decoderThread.Start();
            }

            errorMessage = string.Empty;
            return true;
        }
        catch (COMException comEx)
        {
            LastError = AudioErrorCode.DecodeError;
            LastErrorMessage = errorMessage =
                $"Windows thiếu bộ giải mã Media Foundation cho tệp này (0x{comEx.HResult:X8}). Hãy dùng tệp WAV PCM hoặc cài Windows Media Feature Pack.";
            _logger?.Warn(errorMessage);
            return false;
        }
        catch (Exception ex)
        {
            LastError = AudioErrorCode.DecodeError;
            LastErrorMessage = errorMessage = $"Không thể đọc tệp nhạc nền: {ex.Message}";
            _logger?.Warn(errorMessage);
            return false;
        }
    }

    public bool TryLoadSynthesizedTrack(string trackTitle, float[] samples48kMono, out string errorMessage)
    {
        Unload();

        if (samples48kMono is null || samples48kMono.Length < TargetSampleRate / 2)
        {
            LastError = AudioErrorCode.DecodeError;
            LastErrorMessage = errorMessage = "Mẫu nhạc tổng hợp không hợp lệ.";
            return false;
        }

        try
        {
            var byteBytes = new byte[samples48kMono.Length * sizeof(float)];
            Buffer.BlockCopy(samples48kMono, 0, byteBytes, 0, byteBytes.Length);
            var memStream = new MemoryStream(byteBytes, writable: false);
            var wf = WaveFormat.CreateIeeeFloatWaveFormat(TargetSampleRate, 1);
            var rawWave = new RawSourceWaveStream(memStream, wf);
            var fmtInfo = WasapiFormatHelper.TryConvertWaveFormat(wf)!;

            lock (_streamLock)
            {
                _waveStream = rawWave;
                _sourceFormat = fmtInfo;
                LoadedFilePath = null;
                LoadedTrackTitle = string.IsNullOrWhiteSpace(trackTitle) ? "C Major Practice" : trackTitle.Trim();
                TotalDuration = TimeSpan.FromSeconds(samples48kMono.Length / (double)TargetSampleRate);
                IsLoaded = true;
                _isPlaying = false;
                _backingRing = new SpscFloatRingBuffer(TargetSampleRate * 5);
                Interlocked.Exchange(ref _playedFrames48k, 0);
                Interlocked.Exchange(ref _seekBaseFrames48k, 0);
                LastError = AudioErrorCode.None;
                LastErrorMessage = null;

                _decodeSignal = new AutoResetEvent(true);
                _decoderCts = new CancellationTokenSource();
                _decoderThread = new Thread(() => RunDecodeWorker(_decoderCts.Token))
                {
                    Name = "VoiceStudio.BackingDecoder",
                    IsBackground = true
                };
                _decoderThread.Start();
            }

            errorMessage = string.Empty;
            return true;
        }
        catch (Exception ex)
        {
            LastError = AudioErrorCode.DecodeError;
            LastErrorMessage = errorMessage = $"Không thể nạp nhạc luyện thanh: {ex.Message}";
            _logger?.Warn(errorMessage);
            return false;
        }
    }

    public void Play()
    {
        if (!IsLoaded)
        {
            return;
        }

        if (CurrentPosition >= TotalDuration - TimeSpan.FromMilliseconds(50))
        {
            Seek(TimeSpan.Zero);
        }

        _isPlaying = true;
        _decodeSignal?.Set();
    }

    public void Pause()
    {
        _isPlaying = false;
    }

    public void Stop()
    {
        _isPlaying = false;
        if (IsLoaded)
        {
            Seek(TimeSpan.Zero);
        }
    }

    public void Seek(TimeSpan position)
    {
        lock (_streamLock)
        {
            if (!IsLoaded || _waveStream is null)
            {
                return;
            }

            var clamped = position < TimeSpan.Zero
                ? TimeSpan.Zero
                : (position > TotalDuration ? TotalDuration : position);

            var ratio = TotalDuration.TotalSeconds > 0
                ? clamped.TotalSeconds / TotalDuration.TotalSeconds
                : 0.0;

            var blockAlign = Math.Max(1, _waveStream.WaveFormat.BlockAlign);
            var rawTarget = (long)(_waveStream.Length * ratio);
            var alignedByte = (rawTarget / blockAlign) * blockAlign;
            alignedByte = Math.Clamp(alignedByte, 0L, Math.Max(0L, _waveStream.Length - blockAlign));

            _pendingSeekTargetByte = alignedByte;
            _pendingSeek = true;
            _backingRing?.Clear();
            Interlocked.Exchange(ref _seekBaseFrames48k, (long)(clamped.TotalSeconds * TargetSampleRate));
            Interlocked.Exchange(ref _playedFrames48k, 0);
            _decodeSignal?.Set();
        }
    }

    public int ReadMono48k(Span<float> destination)
    {
        var ring = _backingRing;
        if (!IsLoaded || !_isPlaying || ring is null || destination.IsEmpty)
        {
            return 0;
        }

        var read = ring.Read(destination);
        if (read > 0)
        {
            Interlocked.Add(ref _playedFrames48k, read);
            if (ring.FillRatio < 0.65)
            {
                _decodeSignal?.Set();
            }
        }
        return read;
    }

    public void Unload()
    {
        _isPlaying = false;

        CancellationTokenSource? cts;
        Thread? thread;
        AutoResetEvent? signal;

        lock (_streamLock)
        {
            cts = _decoderCts;
            thread = _decoderThread;
            signal = _decodeSignal;
            _decoderCts = null;
            _decoderThread = null;
            _decodeSignal = null;
        }

        SafeGuard.TryCancel(cts);

        signal?.Set();
        if (thread is not null && thread.IsAlive)
        {
            thread.Join(TimeSpan.FromSeconds(2));
        }

        cts?.Dispose();
        signal?.Dispose();

        lock (_streamLock)
        {
            _waveStream?.Dispose();
            _waveStream = null;
            _sourceFormat = null;
            IsLoaded = false;
            LoadedFilePath = null;
            LoadedTrackTitle = null;
            TotalDuration = TimeSpan.Zero;
            _backingRing?.Clear();
            _backingRing = null;
            Interlocked.Exchange(ref _playedFrames48k, 0);
            Interlocked.Exchange(ref _seekBaseFrames48k, 0);
        }
    }

    private void RunDecodeWorker(CancellationToken token)
    {
        var resampler = new AdaptiveResampler();
        var srcFmt = _sourceFormat;
        if (srcFmt is null)
        {
            return;
        }

        resampler.Configure(srcFmt.SampleRate, TargetSampleRate);
        var frameBytes = PcmFormatConverter.BytesPerFrame(srcFmt);
        var readBytes = new byte[frameBytes * 2048];
        var monoBuf = new float[2048];
        var resampledBuf = new float[resampler.EstimateMaxOutputSamples(2048) + 32];

        while (!token.IsCancellationRequested)
        {
            var ring = _backingRing;
            if (ring is null)
            {
                break;
            }

            if (_pendingSeek)
            {
                lock (_streamLock)
                {
                    if (_waveStream is not null && _pendingSeek)
                    {
                        _waveStream.Position = _pendingSeekTargetByte;
                        ring.Clear();
                        resampler.Reset();
                        _pendingSeek = false;
                    }
                }
            }

            if (ring.AvailableToWrite < resampledBuf.Length)
            {
                _decodeSignal?.WaitOne(25);
                continue;
            }

            int bytesRead;
            lock (_streamLock)
            {
                if (_waveStream is null)
                {
                    break;
                }

                try
                {
                    bytesRead = _waveStream.Read(readBytes, 0, readBytes.Length);
                }
                catch
                {
                    bytesRead = 0;
                }
            }

            if (bytesRead <= 0)
            {
                if (_isPlaying && ring.AvailableToRead == 0)
                {
                    _isPlaying = false;
                    TrackEnded?.Invoke(this, EventArgs.Empty);
                }

                _decodeSignal?.WaitOne(40);
                continue;
            }

            var monoFrames = PcmFormatConverter.ConvertToMonoFloat(readBytes.AsSpan(0, bytesRead), srcFmt, monoBuf);
            if (monoFrames > 0)
            {
                var outFrames = resampler.Process(monoBuf.AsSpan(0, monoFrames), resampledBuf);
                if (outFrames > 0)
                {
                    ring.Write(resampledBuf.AsSpan(0, outFrames));
                }
            }
        }
    }

    private static WaveStream OpenValidatedWaveStream(string filePath)
    {
        // Inspect file magic bytes instead of trusting extension (docs/03_ARCHITECTURE.md & V-11)
        Span<byte> header = stackalloc byte[12];
        using (var probe = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            probe.ReadExactly(header);
        }

        var isRiffWave = header[..4].SequenceEqual("RIFF"u8) && header.Slice(8, 4).SequenceEqual("WAVE"u8);
        if (isRiffWave)
        {
            var wavReader = new WaveFileReader(filePath);
            if (WasapiFormatHelper.IsSupportedPcmOrFloat(WasapiFormatHelper.TryConvertWaveFormat(wavReader.WaveFormat)))
            {
                return wavReader;
            }
            wavReader.Dispose();
        }

        // Fall back to Windows Media Foundation decoder (handles compressed WAV, MP3, etc.)
        return new MediaFoundationReader(filePath);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Unload();
    }
}
