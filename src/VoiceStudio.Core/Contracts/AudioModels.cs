namespace VoiceStudio.Core.Contracts;

public sealed record AudioFormatInfo(
    int SampleRate,
    int Channels,
    int BitsPerSample,
    bool IsIeeeFloat)
{
    public override string ToString() =>
        $"{SampleRate} Hz, {Channels}ch, {(IsIeeeFloat ? "Float32" : $"PCM{BitsPerSample}")}";
}

public sealed record AudioDeviceInfo(
    string EndpointId,
    string FriendlyName,
    AudioDeviceFlow Flow,
    bool IsDefault,
    bool IsAvailable,
    AudioFormatInfo? NativeFormat,
    bool IsLikelyVirtualCable = false,
    bool IsLikelySpeaker = false,
    bool IsLikelyBluetooth = false)
{
    public override string ToString() => FriendlyName;
}

public sealed record MeterSnapshot(
    float InputPeakDbfs,
    float InputRmsDbfs,
    float OutputPeakDbfs,
    float OutputRmsDbfs,
    long ClipCount,
    long UnderrunCount,
    long OverrunCount,
    double LatencyMs)
{
    public static readonly MeterSnapshot Silent = new(-120f, -120f, -120f, -120f, 0, 0, 0, 0d);
}

public sealed record PitchTelemetry(
    float DetectedFrequencyHz,
    int TargetMidiNote,
    string DetectedNoteName,
    float CentsError,
    float AppliedShiftSemitones,
    bool IsVoiced)
{
    public static readonly PitchTelemetry Inactive = new(0f, 0, "--", 0f, 0f, false);
}

public enum DeviceChangeKind
{
    Added = 0,
    Removed = 1,
    StateChanged = 2,
    DefaultChanged = 3
}

public sealed record DeviceChangeNotification(
    string EndpointId,
    AudioDeviceFlow? Flow,
    DeviceChangeKind Kind);

public sealed record RouteValidationResult(
    bool IsValid,
    AudioErrorCode ErrorCode,
    string Message,
    bool HasSpeakerFeedbackWarning = false,
    bool HasMissingVirtualCableWarning = false,
    bool HasBluetoothLatencyWarning = false);

public sealed record PresetDefinition(
    string Id,
    string Name,
    string Description,
    bool IsFactory,
    VoiceSettings Voice);
