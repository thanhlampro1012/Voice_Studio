using VoiceStudio.Core.Contracts;

namespace VoiceStudio.Core.Presets;

/// <summary>
/// Read-only catalog of the 6 P0 Factory Presets defined in docs/01_PRODUCT.md & docs/08_CONTRACTS.md.
/// </summary>
public static class FactoryPresets
{
    public const string CleanId = "factory-clean";
    public const string DeepId = "factory-deep";
    public const string BrightId = "factory-bright";
    public const string RobotId = "factory-robot";
    public const string RadioId = "factory-radio";
    public const string KaraokeId = "factory-karaoke";

    private static readonly IReadOnlyList<PresetDefinition> AllPresets =
    [
        new(
            Id: CleanId,
            Name: "Clean (Tự nhiên)",
            Description: "Giọng rõ sạch, lọc ồn nhẹ, cân bằng âm lượng tự nhiên cho gọi thoại & học online.",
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
            Name: "Deep (Trầm ấm)",
            Description: "Hạ -3 bán âm và tăng dải trầm +2 dB cho giọng dày, ấm kiểu phát thanh.",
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
            Name: "Bright (Sáng rõ)",
            Description: "Nâng +3 bán âm và dải cao +2 dB giúp giọng sáng, tươi và nổi bật trong game.",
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
            Name: "Robot (Giọng máy)",
            Description: "Biến điệu vòng (Ring Modulation <= 50%) tạo âm sắc kim loại rõ chữ, độ trễ cực thấp.",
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
            Name: "Radio (Bộ đàm)",
            Description: "Lọc thông dải 320–3200 Hz kết hợp nén chặt tạo chất giọng bộ đàm chiến thuật.",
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
            Name: "Karaoke (Phòng thu hát)",
            Description: "Vang Reverb 18% + Echo 12% mượt mà; có thể bật thêm Chỉnh cao độ (Pitch Correction).",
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
