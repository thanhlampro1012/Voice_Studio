using VoiceStudio.Core.Contracts;

namespace VoiceStudio.Core.Routing;

/// <summary>
/// Pure, deterministic 3-route mixer enforcing docs/08_CONTRACTS.md routing & safety invariants:
/// - MasterMute zeroes EVERY route (Voice, Backing, Soundboard).
/// - Monitor = Wet Voice + Backing + Soundboard.
/// - Cable   = Wet Voice + (Backing if backingToCable) + (Soundboard if boardToCable).
/// - Record  = Wet Voice + (Backing if backingToRecording) + (Soundboard if boardToRecording).
/// - Soft-shoulder + hard -1 dBFS brickwall ceiling per route so combined signals never clip.
/// </summary>
public static class RouteMixMatrix
{
    public const float SafetyCeilingLinear = 0.891250938f; // -1 dBFS

    public static void MixMonitorRoute(
        ReadOnlySpan<float> wetVoice,
        ReadOnlySpan<float> backing,
        ReadOnlySpan<float> soundboard,
        RoutingSettings routing,
        bool masterMute,
        Span<float> destination) =>
        MixCore(
            wetVoice,
            backing,
            (float)Math.Clamp(routing.BackingVolume, 0.0, 1.0),
            soundboard,
            (float)Math.Clamp(routing.BoardVolume, 0.0, 1.0),
            masterMute,
            destination);

    public static void MixCableRoute(
        ReadOnlySpan<float> wetVoice,
        ReadOnlySpan<float> backing,
        ReadOnlySpan<float> soundboard,
        RoutingSettings routing,
        bool masterMute,
        Span<float> destination) =>
        MixCore(
            wetVoice,
            backing,
            routing.BackingToCable ? (float)Math.Clamp(routing.BackingVolume, 0.0, 1.0) : 0f,
            soundboard,
            routing.BoardToCable ? (float)Math.Clamp(routing.BoardVolume, 0.0, 1.0) : 0f,
            masterMute,
            destination);

    public static void MixRecordRoute(
        ReadOnlySpan<float> wetVoice,
        ReadOnlySpan<float> backing,
        ReadOnlySpan<float> soundboard,
        RoutingSettings routing,
        bool masterMute,
        Span<float> destination) =>
        MixCore(
            wetVoice,
            backing,
            routing.BackingToRecording ? (float)Math.Clamp(routing.BackingVolume, 0.0, 1.0) : 0f,
            soundboard,
            routing.BoardToRecording ? (float)Math.Clamp(routing.BoardVolume, 0.0, 1.0) : 0f,
            masterMute,
            destination);

    public static void MixCore(
        ReadOnlySpan<float> wetVoice,
        ReadOnlySpan<float> backing,
        float backingGain,
        ReadOnlySpan<float> soundboard,
        float boardGain,
        bool masterMute,
        Span<float> output)
    {
        if (masterMute)
        {
            output.Clear();
            return;
        }

        var count = output.Length;
        for (var i = 0; i < count; i++)
        {
            var v = i < wetVoice.Length && float.IsFinite(wetVoice[i]) ? wetVoice[i] : 0f;
            var b = (backingGain > 0f && i < backing.Length && float.IsFinite(backing[i])) ? backing[i] * backingGain : 0f;
            var s = (boardGain > 0f && i < soundboard.Length && float.IsFinite(soundboard[i])) ? soundboard[i] * boardGain : 0f;

            var sum = v + b + s;
            if (!float.IsFinite(sum))
            {
                output[i] = 0f;
                continue;
            }

            if (MathF.Abs(sum) > 0.75f)
            {
                sum = MathF.Sign(sum) * (0.75f + (SafetyCeilingLinear - 0.75f) * MathF.Tanh((MathF.Abs(sum) - 0.75f) / (SafetyCeilingLinear - 0.75f)));
            }

            output[i] = Math.Clamp(sum, -SafetyCeilingLinear, SafetyCeilingLinear);
        }
    }
}
