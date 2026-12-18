namespace VoiceStudio.Core.Contracts;

public sealed record SettingsValidationResult(
    bool IsValid,
    bool IsNewerSchema,
    bool WasClamped,
    AudioErrorCode ErrorCode,
    string Message,
    AppSettings Settings);

public static class SettingsValidator
{
    private static readonly HashSet<string> ValidKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"
    };

    private static readonly HashSet<string> ValidScales = new(StringComparer.OrdinalIgnoreCase)
    {
        "chromatic", "major", "minor"
    };

    public static SettingsValidationResult ValidateAndNormalize(AppSettings? input)
    {
        if (input is null)
        {
            return new SettingsValidationResult(
                false,
                false,
                false,
                AudioErrorCode.ConfigInvalid,
                "Settings payload is null.",
                AppSettings.CreateDefault());
        }

        if (input.SchemaVersion > AppSettings.CurrentSchemaVersion)
        {
            return new SettingsValidationResult(
                false,
                true,
                false,
                AudioErrorCode.ConfigInvalid,
                $"Unsupported newer schemaVersion {input.SchemaVersion} (current: {AppSettings.CurrentSchemaVersion}).",
                AppSettings.CreateDefault());
        }

        if (input.SchemaVersion <= 0)
        {
            return new SettingsValidationResult(
                false,
                false,
                false,
                AudioErrorCode.ConfigInvalid,
                $"Invalid schemaVersion {input.SchemaVersion}.",
                AppSettings.CreateDefault());
        }

        var clamped = false;
        var voice = input.Voice?.Clone() ?? new VoiceSettings();
        var routing = input.Routing?.Clone() ?? new RoutingSettings();

        if (!TrySanitizeVoice(voice, ref clamped, out var voiceError) ||
            !TrySanitizeRouting(routing, ref clamped, out voiceError))
        {
            return new SettingsValidationResult(
                false,
                false,
                false,
                AudioErrorCode.ConfigInvalid,
                voiceError,
                AppSettings.CreateDefault());
        }

        var normalized = new AppSettings
        {
            SchemaVersion = AppSettings.CurrentSchemaVersion,
            Theme = NormalizeChoice(input.Theme, "dark", ["dark", "light"], ref clamped),
            Language = NormalizeChoice(input.Language, "vi", ["vi", "en"], ref clamped),
            StartWithWindows = input.StartWithWindows,
            MinimizeToTray = input.MinimizeToTray,
            OnboardingCompleted = input.OnboardingCompleted,
            ReduceMotion = input.ReduceMotion,
            Hotkey = input.Hotkey,
            MuteHotkey = input.MuteHotkey,
            Quality = NormalizeChoice(input.Quality, "balanced", ["safe", "balanced"], ref clamped),
            InputEndpointId = string.IsNullOrWhiteSpace(input.InputEndpointId) ? null : input.InputEndpointId.Trim(),
            MonitorEndpointId = string.IsNullOrWhiteSpace(input.MonitorEndpointId) ? null : input.MonitorEndpointId.Trim(),
            VirtualRenderEndpointId = string.IsNullOrWhiteSpace(input.VirtualRenderEndpointId) ? null : input.VirtualRenderEndpointId.Trim(),
            MonitorEnabled = input.MonitorEnabled,
            VirtualRouteEnabled = input.VirtualRouteEnabled,
            MasterMute = input.MasterMute,
            RecordingDirectory = string.IsNullOrWhiteSpace(input.RecordingDirectory) ? null : input.RecordingDirectory.Trim(),
            PresetId = string.IsNullOrWhiteSpace(input.PresetId) ? "factory-clean" : input.PresetId.Trim(),
            Voice = voice,
            Routing = routing
        };

        return new SettingsValidationResult(
            true,
            false,
            clamped,
            AudioErrorCode.None,
            clamped ? "Settings loaded with clamped values." : "OK",
            normalized);
    }

    private static bool TrySanitizeVoice(VoiceSettings voice, ref bool clamped, out string error)
    {
        error = string.Empty;

        if (!TryClampFinite(voice.InputGainDb, -24.0, 12.0, "inputGainDb", out var v, ref clamped, out error)) return false;
        voice.InputGainDb = v;

        if (!TryClampFinite(voice.PitchSemitones, -12.0, 12.0, "pitchSemitones", out v, ref clamped, out error)) return false;
        voice.PitchSemitones = v;

        if (!TryClampFinite(voice.GateThresholdDb, -80.0, -20.0, "gateThresholdDb", out v, ref clamped, out error)) return false;
        voice.GateThresholdDb = v;

        if (!TryClampFinite(voice.EqLowDb, -12.0, 12.0, "eqLowDb", out v, ref clamped, out error)) return false;
        voice.EqLowDb = v;

        if (!TryClampFinite(voice.EqMidDb, -12.0, 12.0, "eqMidDb", out v, ref clamped, out error)) return false;
        voice.EqMidDb = v;

        if (!TryClampFinite(voice.EqHighDb, -12.0, 12.0, "eqHighDb", out v, ref clamped, out error)) return false;
        voice.EqHighDb = v;

        if (!TryClampFinite(voice.CompressorThresholdDb, -40.0, 0.0, "compressorThresholdDb", out v, ref clamped, out error)) return false;
        voice.CompressorThresholdDb = v;

        if (!TryClampFinite(voice.CompressorRatio, 1.0, 8.0, "compressorRatio", out v, ref clamped, out error)) return false;
        voice.CompressorRatio = v;

        if (!TryClampFinite(voice.EchoDelayMs, 50.0, 500.0, "echoDelayMs", out v, ref clamped, out error)) return false;
        voice.EchoDelayMs = v;

        if (!TryClampFinite(voice.EchoFeedback, 0.0, 0.55, "echoFeedback", out v, ref clamped, out error)) return false;
        voice.EchoFeedback = v;

        if (!TryClampFinite(voice.EchoWet, 0.0, 0.5, "echoWet", out v, ref clamped, out error)) return false;
        voice.EchoWet = v;

        if (!TryClampFinite(voice.ReverbWet, 0.0, 0.5, "reverbWet", out v, ref clamped, out error)) return false;
        voice.ReverbWet = v;

        if (!TryClampFinite(voice.TimbreTiltDb, -6.0, 6.0, "timbreTiltDb", out v, ref clamped, out error)) return false;
        voice.TimbreTiltDb = v;

        if (string.IsNullOrWhiteSpace(voice.CharacterMode))
        {
            voice.CharacterMode = "normal";
        }
        else
        {
            voice.CharacterMode = NormalizeChoice(voice.CharacterMode, "normal", ["normal", "robot", "radio"], ref clamped);
        }

        voice.Correction ??= new PitchCorrectionSettings();
        if (!TryClampFinite(voice.Correction.Strength, 0.0, 1.0, "correction.strength", out v, ref clamped, out error)) return false;
        voice.Correction.Strength = v;

        if (!TryClampFinite(voice.Correction.RetuneMs, 30.0, 250.0, "correction.retuneMs", out v, ref clamped, out error)) return false;
        voice.Correction.RetuneMs = v;

        if (!ValidKeys.Contains(voice.Correction.Key ?? string.Empty))
        {
            voice.Correction.Key = "C";
            clamped = true;
        }
        else
        {
            voice.Correction.Key = voice.Correction.Key!.ToUpperInvariant();
        }

        if (!ValidScales.Contains(voice.Correction.Scale ?? string.Empty))
        {
            voice.Correction.Scale = "chromatic";
            clamped = true;
        }
        else
        {
            voice.Correction.Scale = voice.Correction.Scale!.ToLowerInvariant();
        }

        return true;
    }

    private static bool TrySanitizeRouting(RoutingSettings routing, ref bool clamped, out string error)
    {
        error = string.Empty;

        if (!TryClampFinite(routing.MonitorVolume, 0.0, 1.0, "routing.monitorVolume", out var v, ref clamped, out error)) return false;
        routing.MonitorVolume = v;

        if (!TryClampFinite(routing.BackingVolume, 0.0, 1.0, "routing.backingVolume", out v, ref clamped, out error)) return false;
        routing.BackingVolume = v;

        if (!TryClampFinite(routing.BoardVolume, 0.0, 1.0, "routing.boardVolume", out v, ref clamped, out error)) return false;
        routing.BoardVolume = v;

        return true;
    }

    private static bool TryClampFinite(
        double value,
        double min,
        double max,
        string fieldName,
        out double result,
        ref bool clamped,
        out string error)
    {
        if (!double.IsFinite(value))
        {
            result = 0;
            error = $"Non-finite value in '{fieldName}'.";
            return false;
        }

        if (value < min)
        {
            result = min;
            clamped = true;
        }
        else if (value > max)
        {
            result = max;
            clamped = true;
        }
        else
        {
            result = value;
        }

        error = string.Empty;
        return true;
    }

    private static string NormalizeChoice(string? raw, string fallback, string[] allowed, ref bool clamped)
    {
        if (!string.IsNullOrWhiteSpace(raw))
        {
            foreach (var item in allowed)
            {
                if (string.Equals(raw.Trim(), item, StringComparison.OrdinalIgnoreCase))
                {
                    return item;
                }
            }
        }

        clamped = true;
        return fallback;
    }
}
