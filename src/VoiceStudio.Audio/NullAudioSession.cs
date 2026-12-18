using VoiceStudio.Core.Contracts;
using VoiceStudio.Core.Interfaces;
using VoiceStudio.Core.Session;

namespace VoiceStudio.Audio;

/// <summary>
/// Safe no-hardware audio session placeholder for M0/unit tests.
/// </summary>
public sealed class NullAudioSession : IAudioSession
{
    private readonly SessionStateMachine _stateMachine = new();
    private bool _micMute;
    private bool _bypass;
    private bool _disposed;

    public event EventHandler? StateChanged;

    public EngineState State => _stateMachine.EngineState;
    public RecordState RecordState => _stateMachine.RecordState;
    public QuickCheckState QuickCheckState => _stateMachine.QuickCheckState;
    public bool MasterMute => _stateMachine.MasterMute;
    public bool MicMute => _micMute;
    public bool Bypass => _bypass;
    public AudioErrorCode LastError => _stateMachine.LastError;
    public string? LastErrorMessage => _stateMachine.LastErrorMessage;
    public MeterSnapshot CurrentMeter => MeterSnapshot.Silent;
    public PitchTelemetry CurrentPitch => PitchTelemetry.Inactive;
    public AudioFormatInfo? NegotiatedInputFormat => null;
    public AudioFormatInfo? NegotiatedMonitorFormat => null;
    public AudioFormatInfo? NegotiatedCableFormat => null;

    public Task<bool> StartAsync(AppSettings settings, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return Task.FromResult(false);
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        if (_stateMachine.TryBeginStop())
        {
            _stateMachine.CompleteStop();
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
        return Task.CompletedTask;
    }

    public Task<bool> RebindRoutesIfLiveAsync(AppSettings settings, CancellationToken cancellationToken) =>
        Task.FromResult(true);

    public void UpdateSettings(AppSettings settings)
    {
    }

    public void SetMasterMute(bool muted)
    {
        _stateMachine.SetMasterMute(muted);
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public void SetMicMute(bool muted)
    {
        _micMute = muted;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public void SetBypass(bool bypass)
    {
        _bypass = bypass;
    }

    public void ResetClipCounter()
    {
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
