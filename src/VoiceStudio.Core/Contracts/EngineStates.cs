namespace VoiceStudio.Core.Contracts;

public enum EngineState
{
    Off = 0,
    Starting = 1,
    Live = 2,
    Stopping = 3,
    Error = 4
}

public enum RecordState
{
    Idle = 0,
    Recording = 1,
    Finalizing = 2,
    Error = 3
}

public enum QuickCheckState
{
    Idle = 0,
    Capturing = 1,
    Ready = 2,
    PlayingDry = 3,
    PlayingWet = 4,
    Error = 5
}

public enum QualityMode
{
    Safe = 0,
    Balanced = 1
}

public enum AudioDeviceFlow
{
    Capture = 0,
    Render = 1
}
