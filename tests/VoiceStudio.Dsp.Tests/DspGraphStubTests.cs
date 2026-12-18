using VoiceStudio.Core.Contracts;
using VoiceStudio.Dsp;
using Xunit;

namespace VoiceStudio.Dsp.Tests;

public sealed class DspGraphStubTests
{
    [Fact]
    public void Process_SanitizesNonFinite_AndEnforcesMinusOneDbfsCeiling()
    {
        using var graph = new DspGraphStub();
        var settings = new VoiceSettings { InputGainDb = 12.0 };
        graph.Configure(48000, settings);

        float[] input = [float.NaN, float.PositiveInfinity, float.NegativeInfinity, 2.0f, -2.0f, 0.05f];
        var output = new float[input.Length];

        graph.Process(input, output, masterMute: false);

        Assert.All(output, s => Assert.True(float.IsFinite(s)));
        Assert.Equal(0f, output[0]);
        Assert.Equal(0f, output[1]);
        Assert.Equal(0f, output[2]);
        Assert.InRange(output[3], -DspGraphStub.LimiterCeilingLinear, DspGraphStub.LimiterCeilingLinear);
        Assert.InRange(output[4], -DspGraphStub.LimiterCeilingLinear, DspGraphStub.LimiterCeilingLinear);
        Assert.Equal(DspGraphStub.LimiterCeilingLinear, output[3], 5);
        Assert.Equal(-DspGraphStub.LimiterCeilingLinear, output[4], 5);
    }

    [Fact]
    public void Process_OutputsExactSilence_WhenMasterMuteActive()
    {
        using var graph = new DspGraphStub();
        graph.Configure(48000, new VoiceSettings { InputGainDb = 6.0 });

        float[] input = [0.5f, -0.5f, 0.9f, -0.9f];
        var output = new float[input.Length];

        graph.Process(input, output, masterMute: true);

        Assert.All(output, s => Assert.Equal(0f, s));
    }
}
