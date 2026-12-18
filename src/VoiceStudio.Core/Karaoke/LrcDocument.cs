using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace VoiceStudio.Core.Karaoke;

public sealed record LrcLine(TimeSpan Timestamp, string Text);

public sealed record LrcLookupResult(
    LrcLine? CurrentLine,
    LrcLine? NextLine,
    int CurrentIndex);

/// <summary>
/// Safe, bounded UTF-8 LRC lyric parser and O(log N) timeline synchronizer (F-V07, V12, V-11).
/// Caps file size at 512 KiB and gracefully skips malformed tags/timestamps without throwing.
/// </summary>
public sealed partial class LrcDocument
{
    public const int MaxLrcBytes = 512 * 1024; // 512 KiB cap per docs/03_ARCHITECTURE.md

    private readonly List<LrcLine> _lines;

    private LrcDocument(List<LrcLine> lines, string? title, string? artist)
    {
        _lines = lines;
        Title = title;
        Artist = artist;
    }

    public IReadOnlyList<LrcLine> Lines => _lines;
    public string? Title { get; }
    public string? Artist { get; }

    public static LrcDocument Empty { get; } = new([], null, null);

    [GeneratedRegex(@"\[(\d{1,3}):(\d{2})(?:[\.:](\d{1,3}))?\]", RegexOptions.Compiled)]
    private static partial Regex TimestampRegex();

    [GeneratedRegex(@"^\[(ti|ar|offset):(.*)\]$", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex MetaTagRegex();

    public static LrcDocument LoadFromFile(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            throw new FileNotFoundException("Không tìm thấy tệp lời bài hát LRC.", filePath);
        }

        var info = new FileInfo(filePath);
        if (info.Length > MaxLrcBytes)
        {
            throw new InvalidDataException("Tệp LRC vượt quá giới hạn an toàn 512 KiB.");
        }

        var text = File.ReadAllText(filePath, Encoding.UTF8);
        return Parse(text);
    }

    public static LrcDocument Parse(string? rawContent)
    {
        if (string.IsNullOrWhiteSpace(rawContent))
        {
            return Empty;
        }

        if (Encoding.UTF8.GetByteCount(rawContent) > MaxLrcBytes)
        {
            throw new InvalidDataException("Nội dung LRC vượt quá giới hạn 512 KiB.");
        }

        string? title = null;
        string? artist = null;
        var offsetMs = 0;
        var parsedLines = new List<LrcLine>();

        using var reader = new StringReader(rawContent);
        string? rawLine;
        while ((rawLine = reader.ReadLine()) is not null)
        {
            var line = rawLine.Trim();
            if (line.Length == 0)
            {
                continue;
            }

            var metaMatch = MetaTagRegex().Match(line);
            if (metaMatch.Success)
            {
                var tag = metaMatch.Groups[1].Value.ToLowerInvariant();
                var val = metaMatch.Groups[2].Value.Trim();
                switch (tag)
                {
                    case "ti":
                        title = val;
                        break;
                    case "ar":
                        artist = val;
                        break;
                    case "offset":
                        if (int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedOffset))
                        {
                            offsetMs = Math.Clamp(parsedOffset, -60000, 60000);
                        }
                        break;
                }
                continue;
            }

            var matches = TimestampRegex().Matches(line);
            if (matches.Count == 0)
            {
                continue;
            }

            var lastBracketEnd = matches[^1].Index + matches[^1].Length;
            var lyricText = lastBracketEnd < line.Length ? line[lastBracketEnd..].Trim() : string.Empty;
            // Remove any leftover inline karaoke word tags like <00:12.34>
            lyricText = StripInlineTags(lyricText);

            foreach (Match m in matches)
            {
                if (!int.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var minutes) ||
                    !int.TryParse(m.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) ||
                    seconds >= 60)
                {
                    continue;
                }

                var millis = 0;
                if (m.Groups[3].Success)
                {
                    var fracStr = m.Groups[3].Value;
                    if (int.TryParse(fracStr, NumberStyles.None, CultureInfo.InvariantCulture, out var rawFrac))
                    {
                        millis = fracStr.Length switch
                        {
                            1 => rawFrac * 100,
                            2 => rawFrac * 10,
                            _ => rawFrac
                        };
                    }
                }

                var totalMs = Math.Max(0L, ((minutes * 60L + seconds) * 1000L) + millis - offsetMs);
                parsedLines.Add(new LrcLine(TimeSpan.FromMilliseconds(totalMs), lyricText));
            }
        }

        var ordered = parsedLines
            .OrderBy(l => l.Timestamp)
            .ToList();

        return new LrcDocument(ordered, title, artist);
    }

    public LrcLookupResult GetActiveLineAt(TimeSpan position)
    {
        if (_lines.Count == 0)
        {
            return new LrcLookupResult(null, null, -1);
        }

        var lo = 0;
        var hi = _lines.Count - 1;
        var bestIdx = -1;

        while (lo <= hi)
        {
            var mid = lo + ((hi - lo) / 2);
            if (_lines[mid].Timestamp <= position)
            {
                bestIdx = mid;
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }

        if (bestIdx < 0)
        {
            return new LrcLookupResult(null, _lines[0], -1);
        }

        var current = _lines[bestIdx];
        var next = (bestIdx + 1 < _lines.Count) ? _lines[bestIdx + 1] : null;
        return new LrcLookupResult(current, next, bestIdx);
    }

    private static string StripInlineTags(string text)
    {
        if (!text.Contains('<'))
        {
            return text;
        }

        var sb = new StringBuilder(text.Length);
        var inside = false;
        foreach (var ch in text)
        {
            if (ch == '<') inside = true;
            else if (ch == '>' && inside) inside = false;
            else if (!inside) sb.Append(ch);
        }
        return sb.ToString().Trim();
    }
}
