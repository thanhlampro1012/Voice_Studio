using VoiceStudio.Core.Audio;
using VoiceStudio.Core.Contracts;
using VoiceStudio.Core.Routing;
using Xunit;

namespace VoiceStudio.Core.Tests;

public sealed class SoundboardAndRouteMixerTests
{
    [Fact]
    public void SoundboardEngine_CapsPolyphonyAtThree_HandlesSpamTrigger_AndStaysWithinLimiter()
    {
        var board = new SoundboardEngine();
        Assert.Equal(10, board.Clips.Count);

        // Spam trigger 20 times across all 3 sounds (V-13)
        string[] ids = [SoundboardSynthesizer.ChimeId, SoundboardSynthesizer.ClapId, SoundboardSynthesizer.BeepId];
        var block = new float[256];

        for (var spam = 0; spam < 20; spam++)
        {
            Assert.True(board.Trigger(ids[spam % ids.Length]));
            Assert.InRange(board.ActiveVoiceCount, 1, SoundboardEngine.MaxPolyphony);

            var read = board.ReadMono48k(block);
            Assert.Equal(256, read);
            Assert.All(block, s =>
            {
                Assert.True(float.IsFinite(s));
                Assert.InRange(s, -SoundboardEngine.SafetyCeilingLinear - 1e-5f, SoundboardEngine.SafetyCeilingLinear + 1e-5f);
            });
        }

        // StopAll flushes within 1 block (64-sample smooth fade)
        board.StopAll();
        board.ReadMono48k(block);
        Assert.False(board.IsActive);
        Assert.Equal(0, board.ReadMono48k(block));
    }

    [Fact]
    public void RouteMixMatrix_EnforcesOptInFlags_MasterMute_AndPerRouteCeiling()
    {
        float[] voice = [0.6f, -0.6f, 0.7f, -0.7f];
        float[] backing = [0.5f, 0.5f, 0.5f, 0.5f];
        float[] board = [0.5f, -0.5f, 0.5f, -0.5f];

        var routing = new RoutingSettings
        {
            BackingVolume = 1.0,
            BoardVolume = 1.0,
            BackingToCable = false,
            BoardToCable = false,
            BackingToRecording = false,
            BoardToRecording = false
        };

        var monOut = new float[4];
        var cabOut = new float[4];
        var recOut = new float[4];

        // Default flags: Cable and Record receive ONLY wet voice; Monitor receives all 3 (clamped to -1 dBFS)
        RouteMixMatrix.MixMonitorRoute(voice, backing, board, routing, masterMute: false, monOut);
        RouteMixMatrix.MixCableRoute(voice, backing, board, routing, masterMute: false, cabOut);
        RouteMixMatrix.MixRecordRoute(voice, backing, board, routing, masterMute: false, recOut);

        Assert.Equal(0.6f, cabOut[0], 4);
        Assert.Equal(0.6f, recOut[0], 4);
        Assert.True(monOut[0] > cabOut[0]); // Monitor mixed backing + board
        Assert.All(monOut, s => Assert.InRange(s, -RouteMixMatrix.SafetyCeilingLinear, RouteMixMatrix.SafetyCeilingLinear));

        // Opt-in BackingToRecording & BoardToCable
        routing.BackingToRecording = true;
        routing.BoardToCable = true;
        RouteMixMatrix.MixCableRoute(voice, backing, board, routing, masterMute: false, cabOut);
        RouteMixMatrix.MixRecordRoute(voice, backing, board, routing, masterMute: false, recOut);
        Assert.True(cabOut[0] > 0.6f);
        Assert.True(recOut[0] > 0.6f);

        // MasterMute zeroes ALL routes including backing & soundboard (V-09, V-13)
        RouteMixMatrix.MixMonitorRoute(voice, backing, board, routing, masterMute: true, monOut);
        RouteMixMatrix.MixCableRoute(voice, backing, board, routing, masterMute: true, cabOut);
        RouteMixMatrix.MixRecordRoute(voice, backing, board, routing, masterMute: true, recOut);
        Assert.All(monOut, s => Assert.Equal(0f, s));
        Assert.All(cabOut, s => Assert.Equal(0f, s));
        Assert.All(recOut, s => Assert.Equal(0f, s));
    }

    [Fact]
    public void VirtualCableAdvisor_ProvidesClearGuidance_WithAndWithoutInstalledCable()
    {
        var captures = new List<AudioDeviceInfo>
        {
            new("mic-1", "Microphone (Realtek Audio)", AudioDeviceFlow.Capture, true, true, new(48000, 1, 16, false))
        };
        var rendersNoCable = new List<AudioDeviceInfo>
        {
            new("hp-1", "Headphones (Realtek Audio)", AudioDeviceFlow.Render, true, true, new(48000, 2, 32, true))
        };

        var missingDiag = VirtualCableAdvisor.Inspect(captures, rendersNoCable);
        Assert.False(missingDiag.IsVirtualCableDetected);
        Assert.Null(missingDiag.RecommendedRenderEndpoint);
        Assert.NotEmpty(missingDiag.SetupStepsVi);

        var rendersWithCable = new List<AudioDeviceInfo>(rendersNoCable)
        {
            new("vb-in", "CABLE Input (VB-Audio Virtual Cable)", AudioDeviceFlow.Render, false, true, new(48000, 2, 32, true), IsLikelyVirtualCable: true)
        };
        var capturesWithCable = new List<AudioDeviceInfo>(captures)
        {
            new("vb-out", "CABLE Output (VB-Audio Virtual Cable)", AudioDeviceFlow.Capture, false, true, new(48000, 2, 32, true), IsLikelyVirtualCable: true)
        };

        var presentDiag = VirtualCableAdvisor.Inspect(capturesWithCable, rendersWithCable);
        Assert.True(presentDiag.IsVirtualCableDetected);
        Assert.Equal("vb-in", presentDiag.RecommendedRenderEndpoint?.EndpointId);
        Assert.Equal("vb-out", presentDiag.MatchingCaptureEndpoint?.EndpointId);
    }
}
