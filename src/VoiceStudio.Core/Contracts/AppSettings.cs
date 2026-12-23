using System.Text.Json.Serialization;

namespace VoiceStudio.Core.Contracts;

public sealed class HotkeyBinding
{
    [JsonPropertyName("modifiers")]
    public string[] Modifiers { get; set; } = [];

    [JsonPropertyName("key")]
    public string Key { get; set; } = string.Empty;
}

public sealed class PitchCorrectionSettings
{
    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; }

    [JsonPropertyName("key")]
    public string Key { get; set; } = "C";

    [JsonPropertyName("scale")]
    public string Scale { get; set; } = "chromatic";

    [JsonPropertyName("strength")]
    public double Strength { get; set; } = 0.5;

    [JsonPropertyName("retuneMs")]
    public double RetuneMs { get; set; } = 100.0;

    /// <summary>Chỉ dò nốt để vẽ lên màn hình, không kéo giọng về nốt. Không lưu vào tệp cài đặt.</summary>
    [JsonIgnore]
    public bool TrackOnly { get; set; }

    public PitchCorrectionSettings Clone() => new()
    {
        Enabled = Enabled,
        Key = Key,
        Scale = Scale,
        Strength = Strength,
        RetuneMs = RetuneMs,
        TrackOnly = TrackOnly
    };
}

public sealed class VoiceSettings
{
    [JsonPropertyName("inputGainDb")]
    public double InputGainDb { get; set; }

    [JsonPropertyName("pitchSemitones")]
    public double PitchSemitones { get; set; }

    [JsonPropertyName("gateEnabled")]
    public bool GateEnabled { get; set; } = true;

    [JsonPropertyName("gateThresholdDb")]
    public double GateThresholdDb { get; set; } = -55.0;

    [JsonPropertyName("eqLowDb")]
    public double EqLowDb { get; set; }

    [JsonPropertyName("eqMidDb")]
    public double EqMidDb { get; set; }

    [JsonPropertyName("eqHighDb")]
    public double EqHighDb { get; set; }

    [JsonPropertyName("compressorThresholdDb")]
    public double CompressorThresholdDb { get; set; } = -18.0;

    [JsonPropertyName("compressorRatio")]
    public double CompressorRatio { get; set; } = 2.0;

    [JsonPropertyName("echoDelayMs")]
    public double EchoDelayMs { get; set; } = 150.0;

    [JsonPropertyName("echoFeedback")]
    public double EchoFeedback { get; set; } = 0.2;

    [JsonPropertyName("echoWet")]
    public double EchoWet { get; set; }

    [JsonPropertyName("reverbWet")]
    public double ReverbWet { get; set; }

    [JsonPropertyName("characterMode")]
    public string? CharacterMode { get; set; }

    [JsonPropertyName("deEsserEnabled")]
    public bool DeEsserEnabled { get; set; } = true;

    [JsonPropertyName("autoFormantKeep")]
    public bool AutoFormantKeep { get; set; } = true;

    [JsonPropertyName("timbreTiltDb")]
    public double TimbreTiltDb { get; set; }

    [JsonPropertyName("correction")]
    public PitchCorrectionSettings Correction { get; set; } = new();

    public VoiceSettings Clone() => new()
    {
        InputGainDb = InputGainDb,
        PitchSemitones = PitchSemitones,
        GateEnabled = GateEnabled,
        GateThresholdDb = GateThresholdDb,
        EqLowDb = EqLowDb,
        EqMidDb = EqMidDb,
        EqHighDb = EqHighDb,
        CompressorThresholdDb = CompressorThresholdDb,
        CompressorRatio = CompressorRatio,
        EchoDelayMs = EchoDelayMs,
        EchoFeedback = EchoFeedback,
        EchoWet = EchoWet,
        ReverbWet = ReverbWet,
        CharacterMode = CharacterMode,
        DeEsserEnabled = DeEsserEnabled,
        AutoFormantKeep = AutoFormantKeep,
        TimbreTiltDb = TimbreTiltDb,
        Correction = Correction?.Clone() ?? new PitchCorrectionSettings()
    };
}

public sealed class RoutingSettings
{
    [JsonPropertyName("monitorVolume")]
    public double MonitorVolume { get; set; } = 0.5;

    [JsonPropertyName("backingVolume")]
    public double BackingVolume { get; set; } = 0.4;

    [JsonPropertyName("boardVolume")]
    public double BoardVolume { get; set; } = 0.4;

    [JsonPropertyName("backingToCable")]
    public bool BackingToCable { get; set; }

    [JsonPropertyName("boardToCable")]
    public bool BoardToCable { get; set; }

    [JsonPropertyName("backingToRecording")]
    public bool BackingToRecording { get; set; }

    [JsonPropertyName("boardToRecording")]
    public bool BoardToRecording { get; set; }

    public RoutingSettings Clone() => new()
    {
        MonitorVolume = MonitorVolume,
        BackingVolume = BackingVolume,
        BoardVolume = BoardVolume,
        BackingToCable = BackingToCable,
        BoardToCable = BoardToCable,
        BackingToRecording = BackingToRecording,
        BoardToRecording = BoardToRecording
    };
}

public sealed class AppSettings
{
    public const int CurrentSchemaVersion = 1;

    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    [JsonPropertyName("theme")]
    public string Theme { get; set; } = "dark";

    [JsonPropertyName("language")]
    public string Language { get; set; } = "vi";

    [JsonPropertyName("startWithWindows")]
    public bool StartWithWindows { get; set; }

    [JsonPropertyName("minimizeToTray")]
    public bool MinimizeToTray { get; set; } = true;

    [JsonPropertyName("onboardingCompleted")]
    public bool OnboardingCompleted { get; set; }

    [JsonPropertyName("reduceMotion")]
    public bool? ReduceMotion { get; set; }

    [JsonPropertyName("hotkey")]
    public HotkeyBinding? Hotkey { get; set; }

    [JsonPropertyName("muteHotkey")]
    public HotkeyBinding? MuteHotkey { get; set; }

    [JsonPropertyName("quality")]
    public string Quality { get; set; } = "balanced";

    [JsonPropertyName("inputEndpointId")]
    public string? InputEndpointId { get; set; }

    [JsonPropertyName("monitorEndpointId")]
    public string? MonitorEndpointId { get; set; }

    [JsonPropertyName("virtualRenderEndpointId")]
    public string? VirtualRenderEndpointId { get; set; }

    [JsonPropertyName("monitorEnabled")]
    public bool MonitorEnabled { get; set; }

    [JsonPropertyName("virtualRouteEnabled")]
    public bool VirtualRouteEnabled { get; set; }

    [JsonPropertyName("masterMute")]
    public bool MasterMute { get; set; }

    [JsonPropertyName("recordingDirectory")]
    public string? RecordingDirectory { get; set; }

    [JsonPropertyName("presetId")]
    public string PresetId { get; set; } = "factory-clean";

    [JsonPropertyName("voice")]
    public VoiceSettings Voice { get; set; } = new();

    [JsonPropertyName("routing")]
    public RoutingSettings Routing { get; set; } = new();

    public static AppSettings CreateDefault() => new();
}
