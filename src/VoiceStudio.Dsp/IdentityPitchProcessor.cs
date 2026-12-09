namespace VoiceStudio.Dsp;

using VoiceStudio.Core.Interfaces;

/// <summary>
/// M0 passthrough pitch processor stub behind IPitchProcessor contract.
/// Replaced/benchmarked in M1/M2 spike (SmbPitchShiftingSampleProvider vs TD-PSOLA/WSOLA).
/// </summary>
public sealed class IdentityPitchProcessor : IPitchProcessor
{
    public int AlgorithmicLatencySamples => 0;

    public void Configure(int sampleRate, double semitones)
    {
        // M0 stub accepts configuration without side effects.
    }

    public void Process(ReadOnlySpan<float> input, Span<float> output)
    {
        var count = Math.Min(input.Length, output.Length);
        for (var i = 0; i < count; i++)
        {
            var s = input[i];
            output[i] = float.IsFinite(s) ? s : 0f;
        }
    }

    public void Reset()
    {
    }

    public void Dispose()
    {
    }
}
