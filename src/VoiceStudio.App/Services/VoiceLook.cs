using System.Windows;
using System.Windows.Media;
using VoiceStudio.Core.Contracts;
using VoiceStudio.Core.Presets;

namespace VoiceStudio.App.Services;

public enum FaceKind
{
    Person = 0,
    Deep,
    Bright,
    Robot,
    Radio,
    Singer,
    Squirrel,
    Giant,
    Cave
}

/// <summary>Màu và khuôn mặt của một giọng. Mỗi giọng có một mặt riêng để nhận ra ngay mà không cần đọc chữ.</summary>
public sealed record VoiceLook(FaceKind Kind, Color Stage, Color Ink, Color Skin, Color Feature, Color Accent, int Variant = 0)
{
    private static readonly VoiceLook Real = new(FaceKind.Person, Rgb(0xFFC83D), Rgb(0x2B1B00), Rgb(0xF58A5B), Rgb(0x3A1606), Rgb(0xE4573D));

    private static readonly Dictionary<string, VoiceLook> Factory = new(StringComparer.OrdinalIgnoreCase)
    {
        [FactoryPresets.CleanId] = Real,
        [FactoryPresets.DeepId] = new(FaceKind.Deep, Rgb(0x6B2137), Rgb(0xFFE6D6), Rgb(0xE9A06B), Rgb(0x2D0B16), Rgb(0xC4553F)),
        [FactoryPresets.BrightId] = new(FaceKind.Bright, Rgb(0xFF9EC4), Rgb(0x4A1030), Rgb(0xFFE3C2), Rgb(0x4A1030), Rgb(0xFF6F91)),
        [FactoryPresets.RobotId] = new(FaceKind.Robot, Rgb(0x2458E6), Rgb(0xFFFFFF), Rgb(0xD9E4FF), Rgb(0x0B1F55), Rgb(0xFFD23F)),
        [FactoryPresets.RadioId] = new(FaceKind.Radio, Rgb(0x56632B), Rgb(0xF8F4DC), Rgb(0xE3B98A), Rgb(0x1E240D), Rgb(0xF0A93B)),
        [FactoryPresets.KaraokeId] = new(FaceKind.Singer, Rgb(0xD0293F), Rgb(0xFFFFFF), Rgb(0xF6B98C), Rgb(0x43060F), Rgb(0xFFD23F)),
        [FactoryPresets.SquirrelId] = new(FaceKind.Squirrel, Rgb(0x3DB389), Rgb(0x04261A), Rgb(0xC9622F), Rgb(0x2C1006), Rgb(0xF9DDB4)),
        [FactoryPresets.GiantId] = new(FaceKind.Giant, Rgb(0x3F2E86), Rgb(0xF0EAFF), Rgb(0x8FCB62), Rgb(0x16300A), Rgb(0xF6F0D8)),
        [FactoryPresets.CaveId] = new(FaceKind.Cave, Rgb(0x17212F), Rgb(0xDCE8F5), Rgb(0x51668A), Rgb(0x0A111B), Rgb(0xFFE27A)),
    };

    private static readonly (int Stage, int Ink, int Skin, int Feature, int Accent)[] Own =
    [
        (0xFF7F50, 0x33100A, 0xFFE0BD, 0x4A1D10, 0xE2574C),
        (0x8AD1F2, 0x07283A, 0xE8A077, 0x1A2733, 0xD8574B),
        (0x7A3FA8, 0xF8EDFF, 0xF3C29B, 0x2A0E40, 0xE26A8A),
        (0xC7E05A, 0x1F2A05, 0x9B5A3C, 0x231006, 0xE97A5F),
        (0x0F6B66, 0xE4FFFA, 0xFFCFA3, 0x062B29, 0xEE7B5E),
        (0xF2D5C4, 0x3A1A12, 0xB66B4A, 0x2C120A, 0xD84F43),
    ];

    private static readonly Dictionary<string, (string Name, string Description)> English = new(StringComparer.OrdinalIgnoreCase)
    {
        [FactoryPresets.CleanId] = ("Real voice", "Still you, just with less background noise."),
        [FactoryPresets.DeepId] = ("Deep", "Thick and warm, like a late night radio host."),
        [FactoryPresets.BrightId] = ("Bright", "Higher and fresher, a few years younger."),
        [FactoryPresets.RobotId] = ("Robot", "Metal buzz, but every word stays clear."),
        [FactoryPresets.RadioId] = ("Walkie-talkie", "Thin and crackly, calling back to base."),
        [FactoryPresets.KaraokeId] = ("Karaoke", "The echo of a karaoke room."),
        [FactoryPresets.SquirrelId] = ("Squirrel", "Tiny. Talking fast only makes it cuter."),
        [FactoryPresets.GiantId] = ("Giant", "Low and heavy, every word lands like a footstep."),
        [FactoryPresets.CaveId] = ("In a cave", "Your words bounce off the walls and come back."),
    };

    /// <summary>Nền của nút phụ trên sân khấu. Pha màu chữ vào nền; nếu vậy chữ khó đọc thì làm nền sẫm đi.</summary>
    public Color Soft => Contrast(Ink, Blend(Ink, Stage, 0.15)) >= 4.5 ? Blend(Ink, Stage, 0.15) : Blend(Colors.Black, Stage, 0.18);

    public static double Contrast(Color a, Color b)
    {
        var (x, y) = (Luminance(a), Luminance(b));
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    private static Color Blend(Color top, Color bottom, double amount)
    {
        return Color.FromRgb(Mix(top.R, bottom.R), Mix(top.G, bottom.G), Mix(top.B, bottom.B));
        byte Mix(byte t, byte b) => (byte)Math.Round((t * amount) + (b * (1 - amount)));
    }

    private static double Luminance(Color c)
    {
        return (0.2126 * Linear(c.R)) + (0.7152 * Linear(c.G)) + (0.0722 * Linear(c.B));
        static double Linear(byte v) => v / 255.0 <= 0.04045 ? v / 255.0 / 12.92 : Math.Pow(((v / 255.0) + 0.055) / 1.055, 2.4);
    }

    public static VoiceLook For(PresetDefinition? preset)
    {
        if (preset is null)
        {
            return Real;
        }
        if (Factory.TryGetValue(preset.Id, out var look))
        {
            return look;
        }

        // Giọng tự lưu: mã của giọng quyết định màu và kiểu tóc, nên lần nào mở cũng đúng mặt đó.
        var seed = preset.Id.Aggregate(17, (a, c) => unchecked((a * 31) + c)) & 0x7FFFFFFF;
        var tone = Own[seed % Own.Length];
        var kind = preset.Voice.CharacterMode switch
        {
            "robot" => FaceKind.Robot,
            "radio" => FaceKind.Radio,
            _ => FaceKind.Person
        };
        return new VoiceLook(kind, Rgb(tone.Stage), Rgb(tone.Ink), Rgb(tone.Skin), Rgb(tone.Feature), Rgb(tone.Accent), 1 + (seed / 7 % 4));
    }

    public static string NameOf(PresetDefinition? preset, bool english) =>
        preset is null ? string.Empty : english && preset.IsFactory && English.TryGetValue(preset.Id, out var en) ? en.Name : preset.Name;

    public static string DescriptionOf(PresetDefinition? preset, bool english) =>
        preset is null ? string.Empty : english && preset.IsFactory && English.TryGetValue(preset.Id, out var en) ? en.Description : preset.Description;

    public static Color Rgb(int hex) => Color.FromRgb((byte)(hex >> 16), (byte)(hex >> 8), (byte)hex);
}

/// <summary>Màu chung của phần bên phải, đổi theo nền sáng hay tối.</summary>
public static class Look
{
    public static bool IsLight(string? theme) => string.Equals(theme?.Trim(), "light", StringComparison.OrdinalIgnoreCase);

    public static void ApplyTheme(ResourceDictionary target, string? theme)
    {
        var light = IsLight(theme);
        Set("PanelBrush", light ? 0xFFFFFF : 0x1D1C21);
        Set("FieldBrush", light ? 0xF0F0F3 : 0x2B2A31);
        Set("FieldHoverBrush", light ? 0xE3E3E8 : 0x383641);
        Set("LineBrush", light ? 0xDCDBE1 : 0x3B3944);
        Set("TextBrush", light ? 0x17161A : 0xF5F3F7);
        Set("MutedBrush", light ? 0x5E5C66 : 0xB0ADBA);
        Set("OnTextBrush", light ? 0xFFFFFF : 0x17161A);
        Set("DangerBrush", light ? 0xC22B35 : 0xFF8A8A);
        Set("GoodBrush", light ? 0x14784F : 0x6FD3A3);
        Set("WarnBrush", light ? 0x8A5A00 : 0xFFC861);

        void Set(string key, int hex)
        {
            var brush = new SolidColorBrush(VoiceLook.Rgb(hex));
            brush.Freeze();
            target[key] = brush;
        }
    }
}
