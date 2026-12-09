using System.Text;
using VoiceStudio.Core.Contracts;
using VoiceStudio.Core.Interfaces;

namespace VoiceStudio.Storage;

/// <summary>
/// Thread-safe bounded rotating file logger (<= 5 MiB total by default, UTF-8, no audio/secrets).
/// </summary>
public sealed class RotatingFileLogger : IAppLogger
{
    public const long DefaultMaxFileBytes = 1024L * 1024L; // 1 MiB
    public const int DefaultMaxFiles = 5;                  // 5 MiB total cap per docs/08_CONTRACTS.md

    private readonly object _sync = new();
    private readonly string _logDirectory;
    private readonly long _maxFileBytes;
    private readonly int _maxFiles;
    private readonly string _baseFileName;

    public RotatingFileLogger(
        string logDirectory,
        long maxFileBytes = DefaultMaxFileBytes,
        int maxFiles = DefaultMaxFiles,
        string baseFileName = "voicestudio.log")
    {
        if (string.IsNullOrWhiteSpace(logDirectory))
        {
            throw new ArgumentException("Log directory is required.", nameof(logDirectory));
        }

        _logDirectory = logDirectory;
        _maxFileBytes = Math.Clamp(maxFileBytes, 4096L, DefaultMaxFileBytes);
        _maxFiles = Math.Clamp(maxFiles, 1, 10);
        _baseFileName = baseFileName;
    }

    public static string GetDefaultLogDirectory()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(localAppData, "VoiceStudio", "logs");
    }

    public void Info(string message) => WriteLine("INFO", message, AudioErrorCode.None);

    public void Warn(string message) => WriteLine("WARN", message, AudioErrorCode.None);

    public void Error(string message, AudioErrorCode code = AudioErrorCode.None) => WriteLine("ERROR", message, code);

    private void WriteLine(string level, string message, AudioErrorCode code)
    {
        var sanitized = (message ?? string.Empty).Replace("\r", " ").Replace("\n", " ");
        var codePart = code == AudioErrorCode.None ? string.Empty : $" [{code.ToContractCode()}]";
        var entry = $"{DateTimeOffset.UtcNow:yyyy-MM-ddTHH:mm:ss.fffZ} [{level}]{codePart} {sanitized}{Environment.NewLine}";
        var bytes = Encoding.UTF8.GetBytes(entry);

        lock (_sync)
        {
            Directory.CreateDirectory(_logDirectory);
            var activePath = Path.Combine(_logDirectory, _baseFileName);

            if (File.Exists(activePath))
            {
                var info = new FileInfo(activePath);
                if (info.Length + bytes.Length > _maxFileBytes)
                {
                    RotateFiles();
                }
            }

            using var stream = new FileStream(activePath, FileMode.Append, FileAccess.Write, FileShare.Read);
            stream.Write(bytes, 0, bytes.Length);
            stream.Flush();
        }
    }

    private void RotateFiles()
    {
        if (_maxFiles <= 1)
        {
            var onlyPath = Path.Combine(_logDirectory, _baseFileName);
            if (File.Exists(onlyPath))
            {
                File.Delete(onlyPath);
            }
            return;
        }

        var oldestPath = Path.Combine(_logDirectory, $"{_baseFileName}.{_maxFiles - 1}");
        if (File.Exists(oldestPath))
        {
            File.Delete(oldestPath);
        }

        for (var i = _maxFiles - 2; i >= 1; i--)
        {
            var src = Path.Combine(_logDirectory, $"{_baseFileName}.{i}");
            var dst = Path.Combine(_logDirectory, $"{_baseFileName}.{i + 1}");
            if (File.Exists(src))
            {
                File.Move(src, dst, overwrite: true);
            }
        }

        var current = Path.Combine(_logDirectory, _baseFileName);
        if (File.Exists(current))
        {
            var firstArchive = Path.Combine(_logDirectory, $"{_baseFileName}.1");
            File.Move(current, firstArchive, overwrite: true);
        }
    }
}
