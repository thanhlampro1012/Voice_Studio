namespace VoiceStudio.Core.Session;

using VoiceStudio.Core.Contracts;

/// <summary>
/// Thread-safe serialized lifecycle state machine matching docs/08_CONTRACTS.md and docs/12_MVP_REFINEMENT.md.
/// </summary>
public sealed class SessionStateMachine
{
    private readonly object _gate = new();
    private EngineState _engineState = EngineState.Off;
    private RecordState _recordState = RecordState.Idle;
    private QuickCheckState _quickCheckState = QuickCheckState.Idle;
    private bool _masterMute;
    private long _generation;
    private AudioErrorCode _lastError = AudioErrorCode.None;
    private string? _lastErrorMessage;

    public EngineState EngineState
    {
        get { lock (_gate) return _engineState; }
    }

    public RecordState RecordState
    {
        get { lock (_gate) return _recordState; }
    }

    public QuickCheckState QuickCheckState
    {
        get { lock (_gate) return _quickCheckState; }
    }

    public bool MasterMute
    {
        get { lock (_gate) return _masterMute; }
    }

    public long Generation
    {
        get { lock (_gate) return _generation; }
    }

    public AudioErrorCode LastError
    {
        get { lock (_gate) return _lastError; }
    }

    public string? LastErrorMessage
    {
        get { lock (_gate) return _lastErrorMessage; }
    }

    public bool TryBeginStart(out long generation)
    {
        lock (_gate)
        {
            if (_quickCheckState != QuickCheckState.Idle)
            {
                generation = _generation;
                return false;
            }

            if (_engineState != EngineState.Off && _engineState != EngineState.Error)
            {
                generation = _generation;
                return false;
            }

            _engineState = EngineState.Starting;
            _lastError = AudioErrorCode.None;
            _lastErrorMessage = null;
            _generation++;
            generation = _generation;
            return true;
        }
    }

    public bool TryCompleteStart(long expectedGeneration)
    {
        lock (_gate)
        {
            if (expectedGeneration != _generation || _engineState != EngineState.Starting)
            {
                return false;
            }

            _engineState = EngineState.Live;
            return true;
        }
    }

    public bool TryBeginStop()
    {
        lock (_gate)
        {
            if (_engineState == EngineState.Off)
            {
                _quickCheckState = QuickCheckState.Idle;
                return false;
            }

            if (_engineState == EngineState.Stopping)
            {
                return false;
            }

            _engineState = EngineState.Stopping;
            _quickCheckState = QuickCheckState.Idle;
            if (_recordState == RecordState.Recording)
            {
                _recordState = RecordState.Finalizing;
            }

            return true;
        }
    }

    public void CompleteStop()
    {
        lock (_gate)
        {
            _engineState = EngineState.Off;
            if (_recordState == RecordState.Finalizing)
            {
                _recordState = RecordState.Idle;
            }

            _quickCheckState = QuickCheckState.Idle;
            _generation++;
        }
    }

    public void Fail(AudioErrorCode errorCode, string message)
    {
        lock (_gate)
        {
            _engineState = EngineState.Error;
            _lastError = errorCode;
            _lastErrorMessage = message;
            if (_recordState == RecordState.Recording)
            {
                _recordState = RecordState.Finalizing;
            }

            _quickCheckState = QuickCheckState.Idle;
            _generation++;
        }
    }

    public void SetMasterMute(bool muted)
    {
        lock (_gate)
        {
            _masterMute = muted;
        }
    }

    public bool TryBeginRecording()
    {
        lock (_gate)
        {
            if (_engineState != EngineState.Live || _quickCheckState != QuickCheckState.Idle)
            {
                return false;
            }

            if (_recordState != RecordState.Idle && _recordState != RecordState.Error)
            {
                return false;
            }

            _recordState = RecordState.Recording;
            return true;
        }
    }

    public bool TryBeginFinalizeRecording()
    {
        lock (_gate)
        {
            if (_recordState != RecordState.Recording)
            {
                return false;
            }

            _recordState = RecordState.Finalizing;
            return true;
        }
    }

    public void CompleteRecording(bool succeeded = true)
    {
        lock (_gate)
        {
            _recordState = succeeded ? RecordState.Idle : RecordState.Error;
        }
    }

    public bool TryBeginQuickCheckCapture(out long generation)
    {
        lock (_gate)
        {
            if (_engineState != EngineState.Off && _engineState != EngineState.Error)
            {
                generation = _generation;
                return false;
            }

            if (_recordState != RecordState.Idle)
            {
                generation = _generation;
                return false;
            }

            if (_quickCheckState != QuickCheckState.Idle && _quickCheckState != QuickCheckState.Ready && _quickCheckState != QuickCheckState.Error)
            {
                generation = _generation;
                return false;
            }

            _quickCheckState = QuickCheckState.Capturing;
            _generation++;
            generation = _generation;
            return true;
        }
    }

    public bool TryFinishQuickCheckCapture(long expectedGeneration)
    {
        lock (_gate)
        {
            if (expectedGeneration != _generation || _quickCheckState != QuickCheckState.Capturing)
            {
                return false;
            }

            _quickCheckState = QuickCheckState.Ready;
            return true;
        }
    }

    public bool TryPlayQuickCheck(bool wet)
    {
        lock (_gate)
        {
            if (_engineState != EngineState.Off && _engineState != EngineState.Error)
            {
                return false;
            }

            if (_quickCheckState is not (QuickCheckState.Ready or QuickCheckState.PlayingDry or QuickCheckState.PlayingWet))
            {
                return false;
            }

            _quickCheckState = wet ? QuickCheckState.PlayingWet : QuickCheckState.PlayingDry;
            return true;
        }
    }

    public void StopQuickCheckPlayback()
    {
        lock (_gate)
        {
            if (_quickCheckState is QuickCheckState.PlayingDry or QuickCheckState.PlayingWet)
            {
                _quickCheckState = QuickCheckState.Ready;
            }
        }
    }

    public void ResetQuickCheck()
    {
        lock (_gate)
        {
            _quickCheckState = QuickCheckState.Idle;
            _generation++;
        }
    }
}
