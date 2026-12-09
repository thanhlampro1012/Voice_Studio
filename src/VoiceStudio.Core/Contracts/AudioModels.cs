namespace VoiceStudio.Core.Contracts;

public sealed record AudioFormatInfo(
    int SampleRate,
    int Channels,
    int BitsPerSample,
    bool IsIeeeFloat);

public sealed record AudioDeviceInfo(
    string EndpointId,
    string FriendlyName,
    AudioDeviceFlow Flow,
    bool IsDefault,
    bool IsAvailable,
    AudioFormatInfo? NativeFormat);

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

public sealed record PresetDefinition(
    string Id,
    string Name,
    string Description,
    bool IsFactory,
    VoiceSettings Voice);
