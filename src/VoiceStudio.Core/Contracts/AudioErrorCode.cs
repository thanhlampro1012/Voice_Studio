namespace VoiceStudio.Core.Contracts;

/// <summary>
/// Typed error codes defined by docs/08_CONTRACTS.md.
/// </summary>
public enum AudioErrorCode
{
    None = 0,
    MicDenied = 1,
    DeviceMissing = 2,
    DeviceBusy = 3,
    FormatUnsupported = 4,
    RouteLoop = 5,
    BufferOverrun = 6,
    DecodeError = 7,
    DiskFull = 8,
    ConfigInvalid = 9
}

public static class AudioErrorCodeExtensions
{
    public static string ToContractCode(this AudioErrorCode code) => code switch
    {
        AudioErrorCode.None => "NONE",
        AudioErrorCode.MicDenied => "MIC_DENIED",
        AudioErrorCode.DeviceMissing => "DEVICE_MISSING",
        AudioErrorCode.DeviceBusy => "DEVICE_BUSY",
        AudioErrorCode.FormatUnsupported => "FORMAT_UNSUPPORTED",
        AudioErrorCode.RouteLoop => "ROUTE_LOOP",
        AudioErrorCode.BufferOverrun => "BUFFER_OVERRUN",
        AudioErrorCode.DecodeError => "DECODE_ERROR",
        AudioErrorCode.DiskFull => "DISK_FULL",
        AudioErrorCode.ConfigInvalid => "CONFIG_INVALID",
        _ => "UNKNOWN"
    };
}
