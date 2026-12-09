namespace VoiceStudio.Dsp;

using VoiceStudio.Core.Contracts;
using VoiceStudio.Core.Interfaces;

/// <summary>
/// M0 DSP foundation graph: enforces finite sanitization and -1 dBFS hard sample ceiling.
/// Real effect nodes are added in M2.
/// </summary>
public sealed class DspGraphStub : IDspGraph
{
    public const float LimiterCeilingLinear = 0.891250938f; // 10^(-1/20) = -1 dBFS

    private float _inputGainLinear = 1.0f;

    public int SampleRate { get; private set; } = 48000;
    public int Channels { get; private set; } = 1;
    public bool Bypass { get; set; }

    public void Configure(int sampleRate, VoiceSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        SampleRate = Math.Clamp(sampleRate, 8000, 192000);
        Channels = 1;

        var gainDb = double.IsFinite(settings.InputGainDb)
            ? Math.Clamp(settings.InputGainDb, -24.0, 12.0)
            : 0.0;
        _inputGainLinear = (float)Math.Pow(10.0, gainDb / 20.0);
    }

    public void Process(ReadOnlySpan<float> input, Span<float> output, bool masterMute)
    {
        var count = Math.Min(input.Length, output.Length);
        if (masterMute)
        {
            output[..count].Clear();
            return;
        }

        var gain = Bypass ? 1.0f : _inputGainLinear;
        for (var i = 0; i < count; i++)
        {
            var sample = input[i];
            if (!float.IsFinite(sample))
            {
                output[i] = 0f;
                continue;
            }

            var scaled = sample * gain;
            if (!float.IsFinite(scaled))
            {
                output[i] = 0f;
                continue;
            }

            // Hard safety ceiling (-1 dBFS) always active, even under Bypass (docs/08_CONTRACTS.md).
            output[i] = Math.Clamp(scaled, -LimiterCeilingLinear, LimiterCeilingLinear);
        }
    }

    public void Reset()
    {
        // Stateless in M0 stub; stateful filters will clear buffers here in M2.
    }

    public void Dispose()
    {
        // No unmanaged resources in M0 stub.
    }
}
