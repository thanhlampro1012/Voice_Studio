using System.Text.Json;
using VoiceStudio.Core.Contracts;
using Xunit;

namespace VoiceStudio.Core.Tests;

public sealed class SettingsValidatorTests
{
    [Fact]
    public void ContractDefaultSettingsJson_LoadsWithSafePrivacyDefaults()
    {
        var path = FindRepoFile("contracts", "default-settings.json");
        var json = File.ReadAllText(path);
        var settings = JsonSerializer.Deserialize<AppSettings>(json);

        var result = SettingsValidator.ValidateAndNormalize(settings);

        Assert.True(result.IsValid);
        Assert.False(result.WasClamped);
        Assert.False(result.Settings.MonitorEnabled);
        Assert.False(result.Settings.VirtualRouteEnabled);
        Assert.False(result.Settings.StartWithWindows);
        Assert.False(result.Settings.MasterMute);
        Assert.False(result.Settings.Voice.Correction.Enabled);
        Assert.Equal("vi", result.Settings.Language);
        Assert.Equal("dark", result.Settings.Theme);
        Assert.Equal("factory-clean", result.Settings.PresetId);
    }

    [Fact]
    public void ValidateAndNormalize_ClampsOutOfRangeValues()
    {
        var settings = AppSettings.CreateDefault();
        settings.Voice.InputGainDb = 99.0;
        settings.Voice.PitchSemitones = -40.0;
        settings.Voice.EchoFeedback = 0.99;
        settings.Routing.MonitorVolume = 5.0;
        settings.Theme = "invalid";

        var result = SettingsValidator.ValidateAndNormalize(settings);

        Assert.True(result.IsValid);
        Assert.True(result.WasClamped);
        Assert.Equal(12.0, result.Settings.Voice.InputGainDb);
        Assert.Equal(-12.0, result.Settings.Voice.PitchSemitones);
        Assert.Equal(0.55, result.Settings.Voice.EchoFeedback);
        Assert.Equal(1.0, result.Settings.Routing.MonitorVolume);
        Assert.Equal("dark", result.Settings.Theme);
    }

    [Fact]
    public void ValidateAndNormalize_RejectsNonFiniteAndNewerSchema()
    {
        var nanSettings = AppSettings.CreateDefault();
        nanSettings.Voice.InputGainDb = double.NaN;
        var nanResult = SettingsValidator.ValidateAndNormalize(nanSettings);
        Assert.False(nanResult.IsValid);
        Assert.Equal(AudioErrorCode.ConfigInvalid, nanResult.ErrorCode);

        var newerSettings = AppSettings.CreateDefault();
        newerSettings.SchemaVersion = AppSettings.CurrentSchemaVersion + 1;
        var newerResult = SettingsValidator.ValidateAndNormalize(newerSettings);
        Assert.False(newerResult.IsValid);
        Assert.True(newerResult.IsNewerSchema);
    }

    private static string FindRepoFile(params string[] segments)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine([dir.FullName, .. segments]);
            if (File.Exists(candidate))
            {
                return candidate;
            }
            dir = dir.Parent;
        }
        throw new FileNotFoundException($"Could not locate repo file: {Path.Combine(segments)}");
    }
}
