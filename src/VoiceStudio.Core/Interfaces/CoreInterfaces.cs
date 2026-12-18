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

public interface IAudioDeviceService : IDisposable
{
    event EventHandler<DeviceChangeNotification>? DeviceChanged;

    IReadOnlyList<AudioDeviceInfo> EnumerateDevices(AudioDeviceFlow flow);
    AudioDeviceInfo? GetDeviceById(string endpointId);
    void StartWatching();
    void StopWatching();
}

public interface IAudioSession : IDisposable
{
    event EventHandler? StateChanged;

    EngineState State { get; }
    RecordState RecordState { get; }
    QuickCheckState QuickCheckState { get; }
    bool MasterMute { get; }
    bool MicMute { get; }
    AudioErrorCode LastError { get; }
    string? LastErrorMessage { get; }
    MeterSnapshot CurrentMeter { get; }
    PitchTelemetry CurrentPitch { get; }
    AudioFormatInfo? NegotiatedInputFormat { get; }
    AudioFormatInfo? NegotiatedMonitorFormat { get; }
    AudioFormatInfo? NegotiatedCableFormat { get; }

    Task<bool> StartAsync(AppSettings settings, CancellationToken cancellationToken);
    Task StopAsync(CancellationToken cancellationToken);
    Task<bool> RebindRoutesIfLiveAsync(AppSettings settings, CancellationToken cancellationToken);
    void UpdateSettings(AppSettings settings);
    void SetMasterMute(bool muted);
    void SetMicMute(bool muted);
    void SetBypass(bool bypass);
    void ResetClipCounter();
}

public interface IDspGraph : IDisposable
{
    int SampleRate { get; }
    int Channels { get; }
    bool Bypass { get; set; }
    int AlgorithmicLatencySamples { get; }
    PitchTelemetry LatestPitchTelemetry { get; }
    void Configure(int sampleRate, VoiceSettings settings, string presetId = "factory-clean", QualityMode quality = QualityMode.Balanced);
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
    TimeSpan RecordedDuration { get; }
    AudioErrorCode LastError { get; }
    string? LastErrorMessage { get; }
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
    PresetDefinition ImportPresetFromJson(string json);
    string ExportPresetToJson(PresetDefinition preset);
}

public interface IAudioSink : IDisposable
{
    long TotalSamplesWritten { get; }
    void Write(ReadOnlySpan<float> samples);
    void Flush();
}
