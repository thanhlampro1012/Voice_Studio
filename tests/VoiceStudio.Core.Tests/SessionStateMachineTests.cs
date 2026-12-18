using VoiceStudio.Core.Contracts;
using VoiceStudio.Core.Session;
using Xunit;

namespace VoiceStudio.Core.Tests;

public sealed class SessionStateMachineTests
{
    [Fact]
    public void InitialState_IsOff_AndMuteFalse()
    {
        var sm = new SessionStateMachine();

        Assert.Equal(EngineState.Off, sm.EngineState);
        Assert.Equal(RecordState.Idle, sm.RecordState);
        Assert.Equal(QuickCheckState.Idle, sm.QuickCheckState);
        Assert.False(sm.MasterMute);
        Assert.Equal(AudioErrorCode.None, sm.LastError);
    }

    [Fact]
    public void StartStopLifecycle_TransitionsCleanly_AndStopIsIdempotent()
    {
        var sm = new SessionStateMachine();

        Assert.True(sm.TryBeginStart(out var gen));
        Assert.Equal(EngineState.Starting, sm.EngineState);
        Assert.False(sm.TryBeginStart(out _)); // Re-entrant start rejected

        Assert.True(sm.TryCompleteStart(gen));
        Assert.Equal(EngineState.Live, sm.EngineState);

        Assert.True(sm.TryBeginStop());
        Assert.Equal(EngineState.Stopping, sm.EngineState);
        Assert.False(sm.TryBeginStop()); // Re-entrant stop returns false safely

        sm.CompleteStop();
        Assert.Equal(EngineState.Off, sm.EngineState);

        // Idempotent Stop from Off
        Assert.False(sm.TryBeginStop());
        Assert.Equal(EngineState.Off, sm.EngineState);
    }

    [Fact]
    public void MasterMute_IsIndependentFromEngineState()
    {
        var sm = new SessionStateMachine();
        sm.SetMasterMute(true);
        Assert.True(sm.MasterMute);
        Assert.Equal(EngineState.Off, sm.EngineState);

        Assert.True(sm.TryBeginStart(out var gen));
        Assert.True(sm.TryCompleteStart(gen));
        Assert.True(sm.MasterMute);

        sm.SetMasterMute(false);
        Assert.False(sm.MasterMute);
    }

    [Fact]
    public void QuickCheck_IsMutuallyExclusiveWithLiveAndRecording()
    {
        var sm = new SessionStateMachine();

        Assert.True(sm.TryBeginQuickCheckCapture(out var qcGen));
        Assert.Equal(QuickCheckState.Capturing, sm.QuickCheckState);
        Assert.False(sm.TryBeginStart(out _)); // Cannot enter Live during Quick Check

        Assert.True(sm.TryFinishQuickCheckCapture(qcGen));
        Assert.Equal(QuickCheckState.Ready, sm.QuickCheckState);
        Assert.True(sm.TryPlayQuickCheck(wet: false));
        Assert.Equal(QuickCheckState.PlayingDry, sm.QuickCheckState);
        Assert.True(sm.TryPlayQuickCheck(wet: true));
        Assert.Equal(QuickCheckState.PlayingWet, sm.QuickCheckState);

        sm.StopQuickCheckPlayback();
        Assert.Equal(QuickCheckState.Ready, sm.QuickCheckState);

        sm.ResetQuickCheck();
        Assert.Equal(QuickCheckState.Idle, sm.QuickCheckState);

        // Now Live + Recording work, and Quick Check is blocked during Live
        Assert.True(sm.TryBeginStart(out var liveGen));
        Assert.True(sm.TryCompleteStart(liveGen));
        Assert.True(sm.TryBeginRecording());
        Assert.False(sm.TryBeginQuickCheckCapture(out _));

        // Failure transitions cleanly and finalizes active recording
        sm.Fail(AudioErrorCode.DeviceMissing, "Mic unplugged");
        Assert.Equal(EngineState.Error, sm.EngineState);
        Assert.Equal(RecordState.Finalizing, sm.RecordState);
        Assert.Equal(AudioErrorCode.DeviceMissing, sm.LastError);
    }
}
