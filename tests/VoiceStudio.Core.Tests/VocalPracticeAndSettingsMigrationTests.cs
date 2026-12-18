using System.Text.Json;
using VoiceStudio.Core.Contracts;
using VoiceStudio.Core.Karaoke;
using Xunit;

namespace VoiceStudio.Core.Tests;

public sealed class VocalPracticeAndSettingsMigrationTests
{
    [Fact]
    public void VocalPracticeTrackSynthesizer_Generates16SecondHeadroomSafe48kTrack_AndValidBilingualLrc()
    {
        var (samples, lrcVi, lrcEn) = VocalPracticeTrackSynthesizer.CreateCMajorPracticeBundle();

        Assert.Equal((int)(VocalPracticeTrackSynthesizer.SampleRate * VocalPracticeTrackSynthesizer.DurationSeconds), samples.Length);

        var maxPeak = 0f;
        for (var i = 0; i < samples.Length; i++)
        {
            Assert.True(float.IsFinite(samples[i]));
            var abs = MathF.Abs(samples[i]);
            if (abs > maxPeak) maxPeak = abs;
        }

        // Non-silent and leaves comfortable headroom below -6 dBFS so live vocals sit cleanly on top
        Assert.InRange(maxPeak, 0.15f, 0.46f);

        // Verify each 4-second chord bar (C, G, Am, F) has active harmonic energy
        const int barLen = VocalPracticeTrackSynthesizer.SampleRate * 4;
        for (var bar = 0; bar < 4; bar++)
        {
            var midIdx = (bar * barLen) + (barLen / 2);
            var barSliceEnergy = 0.0;
            for (var k = 0; k < 1024; k++)
            {
                barSliceEnergy += samples[midIdx + k] * samples[midIdx + k];
            }
            Assert.True(barSliceEnergy > 0.01, $"Expected audible chord energy in bar {bar}");
        }

        Assert.Equal(4, lrcVi.Lines.Count);
        Assert.Equal(4, lrcEn.Lines.Count);
        Assert.Contains("Đô Trưởng", lrcVi.GetActiveLineAt(TimeSpan.FromSeconds(1.0)).CurrentLine?.Text ?? string.Empty);
        Assert.Contains("A Minor", lrcEn.GetActiveLineAt(TimeSpan.FromSeconds(9.0)).CurrentLine?.Text ?? string.Empty);
    }

    [Fact]
    public void SettingsValidator_PreservesBackwardCompatibleV1Defaults_ClampsTimbreTilt_AndValidatesMuteHotkey()
    {
        // Legacy v1 JSON payload without autoFormantKeep, timbreTiltDb, or muteHotkey
        const string legacyV1Json = """
            {
              "schemaVersion": 1,
              "theme": "dark",
              "language": "vi",
              "voice": {
                "inputGainDb": 1.0,
                "pitchSemitones": -3.0
              }
            }
            """;

        var deserialized = JsonSerializer.Deserialize<AppSettings>(legacyV1Json);
        var validLegacy = SettingsValidator.ValidateAndNormalize(deserialized);

        Assert.True(validLegacy.IsValid);
        Assert.True(validLegacy.Settings.Voice.AutoFormantKeep);
        Assert.Equal(0.0, validLegacy.Settings.Voice.TimbreTiltDb);
        Assert.Null(validLegacy.Settings.MuteHotkey);

        // Out-of-range TimbreTiltDb clamps cleanly to [-6, +6] while preserving MuteHotkey
        var custom = AppSettings.CreateDefault();
        custom.Voice.TimbreTiltDb = 18.5;
        custom.Voice.AutoFormantKeep = false;
        custom.MuteHotkey = new HotkeyBinding { Modifiers = ["Ctrl", "Shift"], Key = "M" };

        var clamped = SettingsValidator.ValidateAndNormalize(custom);
        Assert.True(clamped.IsValid);
        Assert.True(clamped.WasClamped);
        Assert.Equal(6.0, clamped.Settings.Voice.TimbreTiltDb);
        Assert.False(clamped.Settings.Voice.AutoFormantKeep);
        Assert.Equal("M", clamped.Settings.MuteHotkey?.Key);

        // Non-finite TimbreTiltDb is rejected with CONFIG_INVALID
        var bad = AppSettings.CreateDefault();
        bad.Voice.TimbreTiltDb = double.NaN;
        var badRes = SettingsValidator.ValidateAndNormalize(bad);
        Assert.False(badRes.IsValid);
        Assert.Equal(AudioErrorCode.ConfigInvalid, badRes.ErrorCode);
    }
}
