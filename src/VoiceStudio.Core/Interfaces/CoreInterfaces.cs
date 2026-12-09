namespace VoiceStudio.Core.Interfaces;

using VoiceStudio.Core.Contracts;

public interface IAppLogger
{
    void Info(string message);
    void Warn(string message);
    void Error(string message, AudioErrorCode code = AudioErrorCode.None);
}

public interface IAudioClock
{
    DateTimeOffset UtcNow { get; }
    long TimestampTicks { get; }
    double ElapsedMilliseconds(long startTicks);
}

public interface IAudioDeviceService
{
    IReadOnlyList<AudioDeviceInfo> EnumerateDevices(AudioDeviceFlow flow);
    AudioDeviceInfo? GetDeviceById(string endpointId);
}

public interface IAudioSession : IDisposable
{
    EngineState State { get; }
    RecordState RecordState { get; }
    QuickCheckState QuickCheckState { get; }
    bool MasterMute { get; }
    AudioErrorCode LastError { get; }
    string? LastErrorMessage { get; }
    MeterSnapshot CurrentMeter { get; }

    Task<bool> StartAsync(AppSettings settings, CancellationToken cancellationToken);
    Task StopAsync(CancellationToken cancellationToken);
    void SetMasterMute(bool muted);
}

public interface IDspGraph : IDisposable
{
    int SampleRate { get; }
    int Channels { get; }
    bool Bypass { get; set; }
    void Configure(int sampleRate, VoiceSettings settings);
    void Process(ReadOnlySpan<float> input, Span<float> output, bool masterMute);
    void Reset();
}

public interface IPitchProcessor : IDisposable
{
    int AlgorithmicLatencySamples { get; }
    void Configure(int sampleRate, double semitones);
    void Process(ReadOnlySpan<float> input, Span<float> output);
    void Reset();
}

public interface IRecorder : IDisposable
{
    RecordState State { get; }
    string? ActivePartialPath { get; }
    Task<string> StartRecordingAsync(string targetDirectory, int sampleRate, int channels, CancellationToken cancellationToken);
    void WriteFrames(ReadOnlySpan<float> interleavedSamples);
    Task<string?> FinalizeAsync(CancellationToken cancellationToken);
    void AbortAndPreservePartial();
}

public interface IPresetStore
{
    IReadOnlyList<PresetDefinition> LoadAll();
    void SaveUserPreset(PresetDefinition preset);
    bool DeleteUserPreset(string id);
}

public interface IAudioSink : IDisposable
{
    long TotalSamplesWritten { get; }
    void Write(ReadOnlySpan<float> samples);
    void Flush();
}
