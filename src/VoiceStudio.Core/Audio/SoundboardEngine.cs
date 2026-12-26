using VoiceStudio.Core.Interfaces;

namespace VoiceStudio.Core.Audio;

/// <summary>
/// Zero-allocation real-time Soundboard mixer with strict bounded polyphony (MaxPolyphony = 3)
/// and click-free voice stealing (F-V08, V11, V-13).
/// </summary>
public sealed class SoundboardEngine : IAuxiliaryAudioSource
{
    public const int MaxPolyphony = 3;
    public const float SafetyCeilingLinear = 0.891250938f; // -1 dBFS

    private readonly Dictionary<string, SoundboardClipInfo> _clips;
    private readonly VoiceSlot[] _slots = new VoiceSlot[MaxPolyphony];
    private readonly object _triggerLock = new(); // non-blocking micro-lock (~50 ns) for UI button trigger vs audio read
    private long _triggerSequence;

    public SoundboardEngine(string? assetsSoundsDirectory = null)
    {
        _clips = new Dictionary<string, SoundboardClipInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var clip in SoundboardSynthesizer.CreateDefaultClips())
        {
            var loadedSamples = TryLoadAssetOverride(assetsSoundsDirectory, clip.Id) ?? clip.Samples48kMono;
            _clips[clip.Id] = clip with { Samples48kMono = loadedSamples };
        }
    }

    public IReadOnlyCollection<SoundboardClipInfo> Clips
    {
        get
        {
            lock (_triggerLock)
            {
                return [.. _clips.Values];
            }
        }
    }

    /// <summary>Thêm tiếng của người dùng. Mẫu đã phải ở 48 kHz, một kênh.</summary>
    public void AddClip(SoundboardClipInfo clip)
    {
        ArgumentNullException.ThrowIfNull(clip);
        lock (_triggerLock)
        {
            _clips[clip.Id] = clip;
        }
    }

    public bool RemoveClip(string clipId)
    {
        lock (_triggerLock)
        {
            for (var i = 0; i < MaxPolyphony; i++)
            {
                if (_slots[i].Active && string.Equals(_slots[i].ClipId, clipId, StringComparison.OrdinalIgnoreCase))
                {
                    _slots[i].StoppingFadeRemaining = 64;
                }
            }
            return _clips.Remove(clipId);
        }
    }

    public bool IsActive
    {
        get
        {
            lock (_triggerLock)
            {
                for (var i = 0; i < MaxPolyphony; i++)
                {
                    if (_slots[i].Active)
                    {
                        return true;
                    }
                }
                return false;
            }
        }
    }

    public int ActiveVoiceCount
    {
        get
        {
            lock (_triggerLock)
            {
                var count = 0;
                for (var i = 0; i < MaxPolyphony; i++)
                {
                    if (_slots[i].Active) count++;
                }
                return count;
            }
        }
    }

    public bool Trigger(string clipId)
    {
        lock (_triggerLock)
        {
            if (!_clips.TryGetValue(clipId, out var clip))
            {
                return false;
            }

            var chosenIdx = -1;
            var oldestSeq = long.MaxValue;

            for (var i = 0; i < MaxPolyphony; i++)
            {
                if (!_slots[i].Active)
                {
                    chosenIdx = i;
                    break;
                }

                if (_slots[i].Sequence < oldestSeq)
                {
                    oldestSeq = _slots[i].Sequence;
                    chosenIdx = i;
                }
            }

            if (chosenIdx < 0)
            {
                chosenIdx = 0;
            }

            // Capture tail sample of stolen voice for 64-sample click-free de-click ramp
            var prevTail = 0f;
            if (_slots[chosenIdx].Active && _slots[chosenIdx].Samples is not null &&
                _slots[chosenIdx].Position < _slots[chosenIdx].Samples!.Length)
            {
                prevTail = _slots[chosenIdx].Samples![_slots[chosenIdx].Position];
            }

            _triggerSequence++;
            _slots[chosenIdx] = new VoiceSlot
            {
                ClipId = clip.Id,
                Samples = clip.Samples48kMono,
                Position = 0,
                Sequence = _triggerSequence,
                StolenTailSample = prevTail,
                StolenFadeRemaining = MathF.Abs(prevTail) > 1e-5f ? 64 : 0,
                StoppingFadeRemaining = 0,
                Active = true
            };
            return true;
        }
    }

    public void StopAll()
    {
        lock (_triggerLock)
        {
            for (var i = 0; i < MaxPolyphony; i++)
            {
                if (_slots[i].Active)
                {
                    // Trigger fast 64-sample (~1.3 ms) smooth flush fade-out
                    _slots[i].StoppingFadeRemaining = 64;
                }
            }
        }
    }

    public void FlushImmediate()
    {
        lock (_triggerLock)
        {
            Array.Clear(_slots);
        }
    }

    public double GetClipProgress(string clipId)
    {
        lock (_triggerLock)
        {
            var maxProg = 0.0;
            for (var i = 0; i < MaxPolyphony; i++)
            {
                if (_slots[i].Active &&
                    _slots[i].Samples is { Length: > 0 } arr &&
                    string.Equals(_slots[i].ClipId, clipId, StringComparison.OrdinalIgnoreCase))
                {
                    var p = Math.Clamp(_slots[i].Position / (double)arr.Length, 0.0, 1.0);
                    if (p > maxProg) maxProg = p;
                }
            }
            return maxProg;
        }
    }

    public int ReadMono48k(Span<float> destination)
    {
        if (destination.IsEmpty)
        {
            return 0;
        }

        destination.Clear();

        lock (_triggerLock)
        {
            var anyRendered = false;

            for (var sIdx = 0; sIdx < MaxPolyphony; sIdx++)
            {
                ref var slot = ref _slots[sIdx];
                if (!slot.Active || slot.Samples is null)
                {
                    continue;
                }

                anyRendered = true;
                var samples = slot.Samples;
                var pos = slot.Position;

                for (var i = 0; i < destination.Length; i++)
                {
                    if (pos >= samples.Length)
                    {
                        slot.Active = false;
                        break;
                    }

                    var val = samples[pos++];

                    // Blend out stolen voice tail smoothly over 64 samples
                    if (slot.StolenFadeRemaining > 0)
                    {
                        var alpha = slot.StolenFadeRemaining / 64.0f;
                        val = (slot.StolenTailSample * alpha) + (val * (1.0f - alpha));
                        slot.StolenFadeRemaining--;
                    }

                    // Fast smooth StopAll flush
                    if (slot.StoppingFadeRemaining > 0)
                    {
                        slot.StoppingFadeRemaining--;
                        val *= slot.StoppingFadeRemaining / 64.0f;
                        if (slot.StoppingFadeRemaining == 0)
                        {
                            slot.Active = false;
                            destination[i] += val;
                            break;
                        }
                    }

                    destination[i] += val;
                }

                slot.Position = pos;
                if (pos >= samples.Length)
                {
                    slot.Active = false;
                }
            }

            if (!anyRendered)
            {
                return 0;
            }
        }

        // Enforce bounded peak (-1 dBFS soft-shoulder limiter) even when 3 polyphonic voices overlap
        for (var i = 0; i < destination.Length; i++)
        {
            var sum = destination[i];
            if (!float.IsFinite(sum))
            {
                destination[i] = 0f;
                continue;
            }

            if (MathF.Abs(sum) > 0.72f)
            {
                sum = MathF.Sign(sum) * (0.72f + (SafetyCeilingLinear - 0.72f) * MathF.Tanh((MathF.Abs(sum) - 0.72f) / (SafetyCeilingLinear - 0.72f)));
            }

            destination[i] = Math.Clamp(sum, -SafetyCeilingLinear, SafetyCeilingLinear);
        }

        return destination.Length;
    }

    private static float[]? TryLoadAssetOverride(string? directory, string clipId)
    {
        if (string.IsNullOrWhiteSpace(directory))
        {
            return null;
        }

        try
        {
            var path = Path.Combine(directory, $"{clipId}.wav");
            if (!File.Exists(path))
            {
                return null;
            }

            var info = new FileInfo(path);
            if (info.Length is <= 44 or > (1024 * 1024)) // Cap < 1 MiB per docs/05_PERFORMANCE.md
            {
                return null;
            }

            return SoundboardSynthesizer.TryDecodeMonoPcm16Wav(File.ReadAllBytes(path));
        }
        catch
        {
            return null;
        }
    }

    private struct VoiceSlot
    {
        public string ClipId;
        public float[]? Samples;
        public int Position;
        public long Sequence;
        public float StolenTailSample;
        public int StolenFadeRemaining;
        public int StoppingFadeRemaining;
        public bool Active;
    }
}
