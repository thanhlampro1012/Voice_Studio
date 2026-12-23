using VoiceStudio.Core.Contracts;

namespace VoiceStudio.Core.Presets;

/// <summary>
/// Read-only catalog of the built-in voices defined in docs/01_PRODUCT.md & docs/08_CONTRACTS.md.
/// </summary>
public static class FactoryPresets
{
    public const string CleanId = "factory-clean";
    public const string DeepId = "factory-deep";
    public const string BrightId = "factory-bright";
    public const string RobotId = "factory-robot";
    public const string RadioId = "factory-radio";
    public const string KaraokeId = "factory-karaoke";
    public const string SquirrelId = "factory-squirrel";
    public const string GiantId = "factory-giant";
    public const string CaveId = "factory-cave";

    private static readonly IReadOnlyList<PresetDefinition> AllPresets =
    [
        new(
            Id: CleanId,
            Name: "Giọng thật",
            Description: "Vẫn là bạn, chỉ bớt tiếng ồn xung quanh.",
            IsFactory: true,
            Voice: new VoiceSettings
            {
                InputGainDb = 0.0,
                PitchSemitones = 0.0,
                GateEnabled = true,
                GateThresholdDb = -55.0,
                EqLowDb = 0.0,
                EqMidDb = 0.0,
                EqHighDb = 0.0,
                CompressorThresholdDb = -18.0,
                CompressorRatio = 2.0,
                EchoDelayMs = 150.0,
                EchoFeedback = 0.2,
                EchoWet = 0.0,
                ReverbWet = 0.0,
                CharacterMode = "normal"
            }),
        new(
            Id: DeepId,
            Name: "Trầm",
            Description: "Dày và ấm, như người đọc radio lúc nửa đêm.",
            IsFactory: true,
            Voice: new VoiceSettings
            {
                InputGainDb = 0.5,
                PitchSemitones = -3.0,
                GateEnabled = true,
                GateThresholdDb = -55.0,
                EqLowDb = 2.0,
                EqMidDb = 0.0,
                EqHighDb = -0.5,
                CompressorThresholdDb = -18.0,
                CompressorRatio = 2.4,
                EchoDelayMs = 150.0,
                EchoFeedback = 0.15,
                EchoWet = 0.0,
                ReverbWet = 0.04,
                CharacterMode = "normal"
            }),
        new(
            Id: BrightId,
            Name: "Trong",
            Description: "Cao và tươi, nghe trẻ ra vài tuổi.",
            IsFactory: true,
            Voice: new VoiceSettings
            {
                InputGainDb = 0.0,
                PitchSemitones = 3.0,
                GateEnabled = true,
                GateThresholdDb = -55.0,
                EqLowDb = -1.0,
                EqMidDb = 0.5,
                EqHighDb = 2.0,
                CompressorThresholdDb = -18.0,
                CompressorRatio = 2.2,
                EchoDelayMs = 140.0,
                EchoFeedback = 0.15,
                EchoWet = 0.0,
                ReverbWet = 0.03,
                CharacterMode = "normal"
            }),
        new(
            Id: RobotId,
            Name: "Rô-bốt",
            Description: "Rung như loa kim loại mà vẫn nghe rõ chữ.",
            IsFactory: true,
            Voice: new VoiceSettings
            {
                InputGainDb = 0.0,
                PitchSemitones = 0.0,
                GateEnabled = true,
                GateThresholdDb = -52.0,
                EqLowDb = -1.5,
                EqMidDb = 2.5,
                EqHighDb = 1.0,
                CompressorThresholdDb = -20.0,
                CompressorRatio = 3.0,
                EchoDelayMs = 95.0,
                EchoFeedback = 0.25,
                EchoWet = 0.08,
                ReverbWet = 0.05,
                CharacterMode = "robot"
            }),
        new(
            Id: RadioId,
            Name: "Bộ đàm",
            Description: "Hẹp và rè, như đang gọi về chỉ huy.",
            IsFactory: true,
            Voice: new VoiceSettings
            {
                InputGainDb = 1.5,
                PitchSemitones = 0.0,
                GateEnabled = true,
                GateThresholdDb = -50.0,
                EqLowDb = -6.0,
                EqMidDb = 4.0,
                EqHighDb = -4.0,
                CompressorThresholdDb = -24.0,
                CompressorRatio = 4.5,
                EchoDelayMs = 120.0,
                EchoFeedback = 0.1,
                EchoWet = 0.0,
                ReverbWet = 0.0,
                CharacterMode = "radio"
            }),
        new(
            Id: KaraokeId,
            Name: "Karaoke",
            Description: "Có độ vang của phòng hát.",
            IsFactory: true,
            Voice: new VoiceSettings
            {
                InputGainDb = 0.5,
                PitchSemitones = 0.0,
                GateEnabled = true,
                GateThresholdDb = -58.0,
                EqLowDb = 0.5,
                EqMidDb = 1.0,
                EqHighDb = 2.0,
                CompressorThresholdDb = -19.0,
                CompressorRatio = 2.6,
                EchoDelayMs = 175.0,
                EchoFeedback = 0.24,
                EchoWet = 0.12,
                ReverbWet = 0.18,
                CharacterMode = "normal",
                Correction = new PitchCorrectionSettings
                {
                    Enabled = false, // Opt-in per docs/08_CONTRACTS.md
                    Key = "C",
                    Scale = "major",
                    Strength = 0.65,
                    RetuneMs = 85.0
                }
            }),
        new(
            Id: SquirrelId,
            Name: "Sóc",
            Description: "Nhỏ xíu, nói nhanh cũng thành dễ thương.",
            IsFactory: true,
            Voice: new VoiceSettings
            {
                InputGainDb = 0.5,
                PitchSemitones = 7.0,
                GateThresholdDb = -53.0,
                EqLowDb = -3.0,
                EqMidDb = 0.5,
                EqHighDb = 1.0,
                CompressorRatio = 2.4,
                CharacterMode = "normal",
                AutoFormantKeep = false,
                TimbreTiltDb = 1.0
            }),
        new(
            Id: GiantId,
            Name: "Khổng lồ",
            Description: "Chậm rãi, to đùng, hơi đáng sợ.",
            IsFactory: true,
            Voice: new VoiceSettings
            {
                InputGainDb = 1.0,
                PitchSemitones = -7.0,
                GateThresholdDb = -53.0,
                EqLowDb = 4.0,
                EqMidDb = 0.5,
                EqHighDb = -1.0,
                CompressorThresholdDb = -20.0,
                CompressorRatio = 3.0,
                ReverbWet = 0.08,
                CharacterMode = "normal",
                AutoFormantKeep = false,
                TimbreTiltDb = -1.5
            }),
        new(
            Id: CaveId,
            Name: "Trong hang",
            Description: "Nói một câu, vách đá nhắc lại ba câu.",
            IsFactory: true,
            Voice: new VoiceSettings
            {
                PitchSemitones = -1.0,
                GateThresholdDb = -54.0,
                EqLowDb = 1.0,
                EqHighDb = -2.0,
                CompressorRatio = 2.2,
                EchoDelayMs = 290.0,
                EchoFeedback = 0.45,
                EchoWet = 0.34,
                ReverbWet = 0.38,
                CharacterMode = "normal"
            })
    ];

    public static IReadOnlyList<PresetDefinition> GetAll() =>
        AllPresets.Select(ClonePreset).ToList();

    public static PresetDefinition GetByIdOrClean(string? id)
    {
        var found = AllPresets.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase))
            ?? AllPresets[0];
        return ClonePreset(found);
    }

    public static bool IsFactoryId(string? id) =>
        !string.IsNullOrWhiteSpace(id) &&
        AllPresets.Any(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));

    public static PresetDefinition ClonePreset(PresetDefinition src) =>
        new(src.Id, src.Name, src.Description, src.IsFactory, src.Voice.Clone());
}
