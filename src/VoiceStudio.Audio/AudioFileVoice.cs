using NAudio.Wave;
using VoiceStudio.Core.Audio;
using VoiceStudio.Core.Contracts;
using VoiceStudio.Core.Interfaces;

namespace VoiceStudio.Audio;

/// <summary>
/// Đọc tệp WAV/MP3 về 48 kHz một kênh, và đổi giọng cả một tệp có sẵn bằng đúng chuỗi xử lý lúc nói trực tiếp.
/// Không mở micro, không gửi gì ra mạng.
/// </summary>
public static class AudioFileVoice
{
    public const int SampleRate = 48000;
    public const int MaxConvertSeconds = 30 * 60;

    private const int BlockFrames = 256;

    /// <summary>Giải mã tối đa <paramref name="maxSeconds"/> giây đầu của tệp.</summary>
    public static float[] DecodeMono48k(string filePath, double maxSeconds)
    {
        using var stream = Open(filePath, out var format);
        var limit = (int)Math.Min(int.MaxValue / 8.0, maxSeconds * SampleRate);
        var samples = new List<float>(Math.Min(limit, SampleRate * 8));
        foreach (var chunk in ReadChunks(stream, format))
        {
            var take = Math.Min(chunk.Count, limit - samples.Count);
            samples.AddRange(chunk.Take(take));
            if (samples.Count >= limit)
            {
                break;
            }
        }
        return [.. samples];
    }

    /// <summary>Đỉnh của từng cột để vẽ sóng âm, giá trị từ 0 tới 1.</summary>
    public static float[] ReadPeaks(string filePath, int columns)
    {
        using var stream = Open(filePath, out var format);
        var total = Math.Max(1L, (long)(stream.TotalTime.TotalSeconds * SampleRate));
        var peaks = new float[columns];
        long at = 0;
        foreach (var chunk in ReadChunks(stream, format))
        {
            foreach (var sample in chunk)
            {
                var column = (int)Math.Min(columns - 1, at++ * columns / total);
                peaks[column] = Math.Max(peaks[column], Math.Abs(sample));
            }
        }
        return peaks;
    }

    /// <summary>Đổi giọng <paramref name="sourcePath"/> và ghi ra WAV 48 kHz 16-bit. Trả về số giây đã ghi.</summary>
    public static double Convert(
        string sourcePath,
        string targetPath,
        VoiceSettings voice,
        string presetId,
        Func<IDspGraph> dspFactory,
        IProgress<double>? progress = null,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(voice);
        ArgumentNullException.ThrowIfNull(dspFactory);

        using var stream = Open(sourcePath, out var format);
        if (stream.TotalTime.TotalSeconds > MaxConvertSeconds)
        {
            throw new InvalidDataException("Tệp dài hơn 30 phút. Cắt ngắn bớt rồi thử lại.");
        }

        var totalSamples = Math.Max(1.0, stream.TotalTime.TotalSeconds * SampleRate);
        var draft = $"{targetPath}.{Guid.NewGuid():N}.dang-doi";
        long written = 0;
        try
        {
            using (var dsp = dspFactory())
            using (var writer = new WaveFileWriter(draft, new WaveFormat(SampleRate, 16, 1)))
            {
                dsp.Configure(SampleRate, voice, presetId);
                var input = new float[BlockFrames];
                var output = new float[BlockFrames];
                var filled = 0;
                // Bỏ phần trễ của bộ đổi cao độ để tệp mới khớp thời gian với tệp gốc.
                var skip = Math.Max(0, dsp.AlgorithmicLatencySamples);
                var sourceSamples = 0L;

                void Flush(int count = BlockFrames)
                {
                    dsp.Process(input, output, masterMute: false);
                    var limit = Math.Clamp(count, 0, BlockFrames);
                    var from = Math.Min(skip, limit);
                    skip -= from;
                    for (var i = from; i < limit; i++)
                    {
                        writer.WriteSample(output[i]);
                        written++;
                    }
                    filled = 0;
                }

                foreach (var chunk in ReadChunks(stream, format))
                {
                    token.ThrowIfCancellationRequested();
                    foreach (var sample in chunk)
                    {
                        input[filled++] = sample;
                        sourceSamples++;
                        if (filled == BlockFrames)
                        {
                            Flush();
                        }
                    }
                    progress?.Report(Math.Min(1.0, sourceSamples / totalSamples));
                }

                // Cho tiếng vang tắt hẳn rồi mới dừng.
                var tailSeconds = voice.EchoWet > 0.01 || voice.ReverbWet > 0.01 ? 1.5 : 0.05;
                var tail = (long)(tailSeconds * SampleRate) + Math.Max(0, dsp.AlgorithmicLatencySamples);
                while (tail > 0)
                {
                    token.ThrowIfCancellationRequested();
                    var pad = (int)Math.Min(tail, BlockFrames - filled);
                    Array.Clear(input, filled, pad);
                    filled += pad;
                    tail -= pad;
                    if (filled == BlockFrames)
                    {
                        Flush();
                    }
                }
                if (filled > 0)
                {
                    token.ThrowIfCancellationRequested();
                    var remaining = filled;
                    Array.Clear(input, remaining, BlockFrames - remaining);
                    Flush(remaining);
                }
            }

            File.Move(draft, targetPath, overwrite: false);
            return written / (double)SampleRate;
        }
        catch
        {
            if (File.Exists(draft))
            {
                File.Delete(draft);
            }
            throw;
        }
    }

    private static WaveStream Open(string filePath, out AudioFormatInfo format)
    {
        var stream = KaraokeBackingEngine.OpenValidatedWaveStream(filePath);
        var info = WasapiFormatHelper.TryConvertWaveFormat(stream.WaveFormat);
        if (!WasapiFormatHelper.IsSupportedPcmOrFloat(info))
        {
            stream.Dispose();
            throw new InvalidDataException("Không đọc được loại tệp này. Dùng WAV hoặc MP3.");
        }
        format = info!;
        return stream;
    }

    private static IEnumerable<ArraySegment<float>> ReadChunks(WaveStream stream, AudioFormatInfo format)
    {
        const int frames = 2048;
        var resampler = new AdaptiveResampler();
        resampler.Configure(format.SampleRate, SampleRate);
        var bytes = new byte[PcmFormatConverter.BytesPerFrame(format) * frames];
        var mono = new float[frames];
        var resampled = new float[resampler.EstimateMaxOutputSamples(frames) + 32];
        int read;
        while ((read = stream.Read(bytes, 0, bytes.Length)) > 0)
        {
            var count = PcmFormatConverter.ConvertToMonoFloat(bytes.AsSpan(0, read), format, mono);
            var produced = resampler.Process(mono.AsSpan(0, count), resampled);
            if (produced > 0)
            {
                yield return new ArraySegment<float>(resampled, 0, produced);
            }
        }
    }
}
