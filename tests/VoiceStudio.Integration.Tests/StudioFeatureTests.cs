using System.IO;
using VoiceStudio.App.Services;
using VoiceStudio.Audio;
using VoiceStudio.Core.Audio;
using VoiceStudio.Core.Contracts;
using VoiceStudio.Core.Presets;
using VoiceStudio.Dsp;
using VoiceStudio.Storage;
using Xunit;

namespace VoiceStudio.Integration.Tests;

/// <summary>Các tính năng của bản 0.10: giọng và tiếng động mới, đổi giọng cả tệp, tiếng tự thêm, đổi tên bản thu, dò nốt.</summary>
public sealed class StudioFeatureTests : IDisposable
{
    private const int Rate = 48000;
    private readonly string _dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"voicestudio_1_{Guid.NewGuid():N}")).FullName;

    [Fact]
    public void FactoryVoices_AllHaveOwnFaceEnglishNameAndReadableStage()
    {
        var voices = FactoryPresets.GetAll();
        Assert.Equal(9, voices.Count);
        Assert.Equal(9, voices.Select(v => VoiceLook.For(v).Kind).Distinct().Count());
        foreach (var voice in voices)
        {
            var look = VoiceLook.For(voice);
            Assert.False(string.IsNullOrWhiteSpace(VoiceLook.NameOf(voice, english: true)));
            Assert.NotEqual(voice.Description, VoiceLook.DescriptionOf(voice, english: true));
            Assert.True(VoiceLook.Contrast(look.Ink, look.Stage) >= 4.5, voice.Name);
            Assert.True(VoiceLook.Contrast(look.Ink, look.Soft) >= 4.5, voice.Name);
        }

        // Giọng tự lưu: màu nào cũng phải đọc được, và cùng một mã luôn ra cùng một mặt.
        for (var i = 0; i < 60; i++)
        {
            var own = new PresetDefinition($"user-{i}", "Của mình", string.Empty, IsFactory: false, new VoiceSettings());
            var look = VoiceLook.For(own);
            Assert.Equal(look, VoiceLook.For(own));
            Assert.True(VoiceLook.Contrast(look.Ink, look.Stage) >= 4.5);
            Assert.True(VoiceLook.Contrast(look.Ink, look.Soft) >= 4.5);
        }
    }

    [Fact]
    public void BuiltInSounds_AreAudible_Bounded_AndEndQuietly()
    {
        var board = new SoundboardEngine();
        Assert.Equal(10, board.Clips.Count);
        foreach (var clip in board.Clips)
        {
            Assert.InRange(clip.Samples48kMono.Length, Rate / 20, Rate * 6);
            Assert.All(clip.Samples48kMono, s => Assert.InRange(s, -1f, 1f));
            Assert.True(clip.Samples48kMono.Max(Math.Abs) > 0.1f, clip.DisplayNameVi);
            Assert.True(Math.Abs(clip.Samples48kMono[^1]) < 0.02f, $"{clip.DisplayNameVi} bị cắt cụt ở cuối");
        }
    }

    [Theory]
    [InlineData(FactoryPresets.CleanId)]
    [InlineData(FactoryPresets.SquirrelId)]
    [InlineData(FactoryPresets.GiantId)]
    [InlineData(FactoryPresets.CaveId)]
    public void ConvertFile_WritesNewWav_KeepsSource_AndStaysInTime(string presetId)
    {
        var source = WriteTone("nguon.wav", 220, 2.0);
        var before = File.ReadAllBytes(source);
        var target = Path.Combine(_dir, "moi.wav");
        var last = 0.0;

        var seconds = AudioFileVoice.Convert(source, target, FactoryPresets.GetByIdOrClean(presetId).Voice, presetId, () => new VoiceDspGraph(), new Inline(v => last = v));

        Assert.Equal(before, File.ReadAllBytes(source));
        Assert.InRange(seconds, 1.98, 3.7);
        Assert.Equal(1.0, last, 2);
        var result = AudioFileVoice.DecodeMono48k(target, 60);
        Assert.True(result.Max(Math.Abs) > 0.05f);
        Assert.All(result, s => Assert.InRange(s, -1f, 1f));
        Assert.Empty(Directory.GetFiles(_dir, "*.dang-doi"));
    }

    [Fact]
    public void ConvertFile_ShiftsPitchTheRightWay()
    {
        var source = WriteTone("nguon.wav", 220, 1.5);
        var (low, same, high) = (CrossingsAfter(-12), CrossingsAfter(0), CrossingsAfter(12));
        Assert.InRange(same, 105, 115);
        Assert.InRange(high, same * 1.6, same * 2.4);
        Assert.InRange(low, same * 0.3, same * 0.7);

        int CrossingsAfter(double semitones)
        {
            var target = Path.Combine(_dir, $"cao{semitones}.wav");
            AudioFileVoice.Convert(source, target, new VoiceSettings { PitchSemitones = semitones, GateEnabled = false }, "thu", () => new VoiceDspGraph());
            var samples = AudioFileVoice.DecodeMono48k(target, 60).AsSpan(Rate / 2, Rate / 2);
            var count = 0;
            for (var i = 1; i < samples.Length; i++)
            {
                if (samples[i - 1] < 0 && samples[i] >= 0) count++;
            }
            return count;
        }
    }

    [Fact]
    public void ConvertFile_Cancelled_LeavesNothingBehind()
    {
        var source = WriteTone("nguon.wav", 220, 2.0);
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() =>
            AudioFileVoice.Convert(source, Path.Combine(_dir, "moi.wav"), new VoiceSettings(), "thu", () => new VoiceDspGraph(), null, cts.Token));
        Assert.Equal([source], Directory.GetFiles(_dir));
    }

    [Fact]
    public void SoundClips_AddReloadRemove_AndIgnoreForeignPaths()
    {
        var folder = Path.Combine(_dir, "sounds");
        var store = new SoundClipStore(folder);
        Assert.Empty(store.LoadAll());

        var clip = store.Add("  Tiếng mèo kêu ngoài sân nhà mình  ", Tone(440, 0.4, 0.05f));
        Assert.True(clip.DisplayNameVi.Length <= 24);
        var loaded = Assert.Single(new SoundClipStore(folder).LoadAll());
        Assert.Equal(clip.Id, loaded.Id);
        Assert.InRange(loaded.Samples48kMono.Max(Math.Abs), 0.3f, 0.75f);

        Assert.Throws<InvalidDataException>(() => store.Add("im", new float[Rate]));
        for (var i = 1; i < SoundClipStore.MaxClips; i++)
        {
            store.Add($"t{i}", Tone(300, 0.1, 0.4f));
        }
        Assert.Throws<InvalidOperationException>(() => store.Add("thừa", Tone(300, 0.1, 0.4f)));

        Assert.True(store.Remove(clip.Id));
        Assert.False(store.Remove(clip.Id));
        Assert.False(File.Exists(Path.Combine(folder, $"{clip.Id}.wav")));

        // Tệp danh sách bị sửa tay để trỏ ra ngoài thì mục đó bị bỏ qua.
        File.WriteAllText(Path.Combine(folder, "danh-sach.json"), """[{"id":"..\\..\\nguon","name":"lạ"}]""");
        Assert.Empty(store.LoadAll());
    }

    [Fact]
    public void Recording_Rename_MovesFile_AvoidsOverwrite_AndCleansName()
    {
        var index = new RecordingIndexStore(Path.Combine(_dir, "index.json"));
        var first = Entry(WriteTone("rec_1.wav", 220, 0.2));
        var second = Entry(WriteTone("rec_2.wav", 330, 0.2));
        index.AddEntry(first);
        index.AddEntry(second);

        Assert.Equal("Bài hát.wav", index.RenameEntry(first.Id, "Bài hát.wav")!.FileName);
        Assert.Equal("Bài hát 2.wav", index.RenameEntry(second.Id, "Bài hát")!.FileName);
        var odd = index.RenameEntry(second.Id, "a/b:c?")!;
        Assert.Equal(_dir, Path.GetDirectoryName(odd.FilePath));
        Assert.True(File.Exists(odd.FilePath));
        Assert.Throws<InvalidDataException>(() => index.RenameEntry(first.Id, "   "));
        Assert.Null(index.RenameEntry("không-có", "x"));
        Assert.Equal(2, new RecordingIndexStore(Path.Combine(_dir, "index.json")).LoadEntries().Count);
    }

    [Fact]
    public void TrackOnly_ReadsTheNote_WithoutTouchingTheVoice()
    {
        var corrector = new YinPitchCorrector();
        corrector.Configure(Rate, new PitchCorrectionSettings { Enabled = false, TrackOnly = true, Key = "C", Scale = "chromatic", Strength = 1 });
        var tone = Tone(452, 0.5, 0.3f);
        for (var i = 0; i + 256 <= tone.Length; i += 256)
        {
            Assert.Equal(0f, corrector.AnalyzeBlock(tone.AsSpan(i, 256)));
        }
        Assert.True(corrector.LatestTelemetry.IsVoiced);
        Assert.InRange(corrector.LatestTelemetry.DetectedFrequencyHz, 446f, 458f);
        Assert.StartsWith("A", corrector.LatestTelemetry.DetectedNoteName);
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static float[] Tone(double hz, double seconds, float gain) =>
        [.. Enumerable.Range(0, (int)(Rate * seconds)).Select(i => gain * MathF.Sin((float)(2 * Math.PI * hz * i / Rate)))];

    private string WriteTone(string name, double hz, double seconds)
    {
        var path = Path.Combine(_dir, name);
        File.WriteAllBytes(path, SoundboardSynthesizer.EncodeMonoPcm16Wav(Tone(hz, seconds, 0.3f)));
        return path;
    }

    private static RecordingEntry Entry(string path) => new() { FilePath = path, FileName = Path.GetFileName(path) };

    private sealed class Inline(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }
}
