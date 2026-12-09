using VoiceStudio.Core.Contracts;
using VoiceStudio.Core.Interfaces;
using VoiceStudio.Core.Session;

namespace VoiceStudio.Audio;

/// <summary>
/// M0 safe audio session placeholder: never enumerates, opens, or activates audio hardware.
/// Replaced with real WASAPI session controller in M1 (V02/V03).
/// </summary>
public sealed class NullAudioSession : IAudioSession
{
    private readonly SessionStateMachine _stateMachine = new();
    private bool _disposed;

    public EngineState State => _stateMachine.EngineState;
    public RecordState RecordState => _stateMachine.RecordState;
    public QuickCheckState QuickCheckState => _stateMachine.QuickCheckState;
    public bool MasterMute => _stateMachine.MasterMute;
    public AudioErrorCode LastError => _stateMachine.LastError;
    public string? LastErrorMessage => _stateMachine.LastErrorMessage;
    public MeterSnapshot CurrentMeter => MeterSnapshot.Silent;

    public Task<bool> StartAsync(AppSettings settings, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        // M0 intentionally does not activate any audio devices.
        return Task.FromResult(false);
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        if (_stateMachine.TryBeginStop())
        {
            _stateMachine.CompleteStop();
        }
        return Task.CompletedTask;
    }

    public void SetMasterMute(bool muted)
    {
        _stateMachine.SetMasterMute(muted);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_stateMachine.TryBeginStop())
        {
            _stateMachine.CompleteStop();
        }
    }
}
