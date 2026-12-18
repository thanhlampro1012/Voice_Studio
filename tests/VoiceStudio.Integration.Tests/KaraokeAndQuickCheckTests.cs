using VoiceStudio.Audio;
using VoiceStudio.Core.Audio;
using VoiceStudio.Core.Contracts;
using VoiceStudio.Core.Interfaces;
using VoiceStudio.Core.Session;
using Xunit;

namespace VoiceStudio.Integration.Tests;

public sealed class KaraokeAndQuickCheckTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"voicestudio_m4_{Guid.NewGuid():N}");

    [Fact]
    public async Task KaraokeBackingEngine_StreamsValidWav_SupportsSeek_AndRejectsCorruptFile()
    {
        Directory.CreateDirectory(_tempDir);

        // 1. Corrupt file masquerading with .wav extension must fail gracefully without throwing (V-11)
        var badPath = Path.Combine(_tempDir, "fake_corrupt.wav");
        await File.WriteAllBytesAsync(badPath, new byte[256]); // all zeros, invalid RIFF/WAVE

        using var engine = new KaraokeBackingEngine();
        Assert.False(engine.TryLoadTrack(badPath, out var err));
        Assert.Equal(AudioErrorCode.DecodeError, engine.LastError);
        Assert.False(string.IsNullOrWhiteSpace(err));

        // 2. Valid 2.0-second 48 kHz WAV track streams and seeks cleanly
        var goodWavPath = Path.Combine(_tempDir, "backing_track.wav");
        var samples = new float[48000 * 2];
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = 0.3f * MathF.Sin(2f * MathF.PI * 330f * i / 48000f);
        }
        await File.WriteAllBytesAsync(goodWavPath, SoundboardSynthesizer.EncodeMonoPcm16Wav(samples));

        Assert.True(engine.TryLoadTrack(goodWavPath, out _));
        Assert.True(engine.IsLoaded);
        Assert.InRange(engine.TotalDuration.TotalSeconds, 1.95, 2.05);

        engine.Play();
        await Task.Delay(80); // Allow background streaming decoder to prefill ring

        var outBuf = new float[1024];
        var read = engine.ReadMono48k(outBuf);
        Assert.Equal(1024, read);
        Assert.Contains(outBuf, s => MathF.Abs(s) > 0.05f);

        engine.Seek(TimeSpan.FromSeconds(1.0));
        Assert.InRange(engine.CurrentPosition.TotalSeconds, 0.95, 1.15);

        engine.Stop();
        Assert.False(engine.IsPlaying);
    }

    [Fact]
    public void QuickCheckController_EnforcesRamCap_MutualExclusion_BlocksCableReplay_AndZerosRamOnClose()
    {
        // Verify RAM budget <= 4.0 MiB (480,000 floats * 2 buffers * 4 bytes = 3,840,000 bytes = 3.662 MiB)
        var totalRamBytes = QuickCheckController.MaxSamplesPerChannel * 2L * sizeof(float);
        Assert.True(totalRamBytes <= 4L * 1024L * 1024L);

        var sm = new SessionStateMachine();
        using var fakeDevices = new TestDeviceService();
        using var qc = new QuickCheckController(sm, fakeDevices, () => new SimpleGainTestDsp());

        var synthetic1Sec = new float[48000];
        for (var i = 0; i < synthetic1Sec.Length; i++)
        {
            synthetic1Sec[i] = 0.25f * MathF.Sin(2f * MathF.PI * 220f * i / 48000f);
        }

        // Load synthetic capture -> enters Ready
        var voice = new VoiceSettings { InputGainDb = 6.0 };
        Assert.True(qc.LoadSyntheticSampleForTest(synthetic1Sec, voice));
        Assert.Equal(QuickCheckState.Ready, qc.State);
        Assert.True(qc.HasSampleReady);

        // Live session cannot start while Quick Check holds active state (mutual exclusion V-17)
        Assert.False(sm.TryBeginStart(out _));

        // Dry and Wet come from same source; Wet has +6 dB gain applied (within -1 dBFS ceiling)
        var drySpan = qc.PeekDrySamplesForTest();
        var wetSpan = qc.PeekWetSamplesForTest();
        Assert.Equal(48000, drySpan.Length);
        Assert.Equal(48000, wetSpan.Length);
        Assert.True(wetSpan[100] > drySpan[100]);

        // Rejects replay into Virtual Cable render endpoint!
        Assert.False(qc.TryPlaySample(playWet: true, outputRenderEndpointId: "cable-in", monitorVolume: 0.5, masterMute: false, out var cableErr));
        Assert.Contains("Virtual Cable", cableErr, StringComparison.OrdinalIgnoreCase);

        // CancelAndClearRam releases and zeroes RAM buffers & restores Idle so Live can start
        qc.CancelAndClearRam();
        Assert.Equal(QuickCheckState.Idle, qc.State);
        Assert.False(qc.HasSampleReady);
        Assert.True(qc.PeekDrySamplesForTest().IsEmpty);
        Assert.True(qc.PeekWetSamplesForTest().IsEmpty);
        Assert.True(sm.TryBeginStart(out _));
    }

    [Fact]
    public void QuickCheckController_ReprocessWetBuffer_UpdatesWetInRamImmediatelyWithoutAlteringDry()
    {
        var sm = new SessionStateMachine();
        using var fakeDevices = new TestDeviceService();
        using var qc = new QuickCheckController(sm, fakeDevices, () => new SimpleGainTestDsp());

        var synthetic = new float[24000];
        for (var i = 0; i < synthetic.Length; i++)
        {
            synthetic[i] = 0.20f * MathF.Sin(2f * MathF.PI * 220f * i / 48000f);
        }

        Assert.True(qc.LoadSyntheticSampleForTest(synthetic, new VoiceSettings { InputGainDb = 0.0 }));
        var initialDrySample = qc.PeekDrySamplesForTest()[120];
        var initialWetSample = qc.PeekWetSamplesForTest()[120];
        Assert.Equal(initialDrySample, initialWetSample, precision: 4);

        // User tweaks InputGainDb to +6 dB after mic is already closed -> Wet updates in RAM, Dry stays untouched!
        var updated = AppSettings.CreateDefault();
        updated.Voice.InputGainDb = 6.0;
        Assert.True(qc.ReprocessWetBuffer(updated));

        Assert.Equal(initialDrySample, qc.PeekDrySamplesForTest()[120], precision: 5);
        Assert.True(MathF.Abs(qc.PeekWetSamplesForTest()[120]) > MathF.Abs(initialWetSample) * 1.8f);
    }

    [Fact]
    public async Task KaraokeBackingEngine_TryLoadSynthesizedTrack_StreamsAndSeeksCMajorPracticeInRam()
    {
        var bundle = VoiceStudio.Core.Karaoke.VocalPracticeTrackSynthesizer.CreateCMajorPracticeBundle();
        using var engine = new KaraokeBackingEngine();

        Assert.True(engine.TryLoadSynthesizedTrack("C Major Practice", bundle.Samples48kMono, out var err));
        Assert.True(string.IsNullOrEmpty(err));
        Assert.True(engine.IsLoaded);
        Assert.InRange(engine.TotalDuration.TotalSeconds, 15.9, 16.1);

        engine.Play();
        await Task.Delay(70);

        var buf = new float[1024];
        var read = engine.ReadMono48k(buf);
        Assert.Equal(1024, read);
        Assert.Contains(buf, x => MathF.Abs(x) > 0.02f);

        engine.Seek(TimeSpan.FromSeconds(8.5));
        Assert.InRange(engine.CurrentPosition.TotalSeconds, 8.4, 8.7);
        engine.Unload();
        Assert.False(engine.IsLoaded);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    private sealed class TestDeviceService : IAudioDeviceService
    {
        public event EventHandler<DeviceChangeNotification>? DeviceChanged { add { } remove { } }

        public IReadOnlyList<AudioDeviceInfo> EnumerateDevices(AudioDeviceFlow flow) =>
            flow == AudioDeviceFlow.Render
                ? [new AudioDeviceInfo("cable-in", "CABLE Input (VB-Audio Virtual Cable)", AudioDeviceFlow.Render, false, true, new(48000, 2, 32, true), IsLikelyVirtualCable: true)]
                : [];

        public AudioDeviceInfo? GetDeviceById(string endpointId) => null;
        public void StartWatching() { }
        public void StopWatching() { }
        public void Dispose() { }
    }

    private sealed class SimpleGainTestDsp : IDspGraph
    {
        private float _gain = 1f;
        public int SampleRate => 48000;
        public int Channels => 1;
        public bool Bypass { get; set; }
        public int AlgorithmicLatencySamples => 0;
        public PitchTelemetry LatestPitchTelemetry => PitchTelemetry.Inactive;

        public void Configure(int sampleRate, VoiceSettings settings, string presetId = "factory-clean", QualityMode quality = QualityMode.Balanced) =>
            _gain = (float)Math.Pow(10.0, settings.InputGainDb / 20.0);

        public void Process(ReadOnlySpan<float> input, Span<float> output, bool masterMute)
        {
            for (var i = 0; i < Math.Min(input.Length, output.Length); i++)
            {
                output[i] = masterMute ? 0f : Math.Clamp(input[i] * _gain, -0.89125f, 0.89125f);
            }
        }

        public void Reset() { }
        public void Dispose() { }
    }
}
