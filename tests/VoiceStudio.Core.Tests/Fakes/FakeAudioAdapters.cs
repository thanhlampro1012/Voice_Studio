using VoiceStudio.Core.Contracts;
using VoiceStudio.Core.Interfaces;
using VoiceStudio.Core.Session;

namespace VoiceStudio.Core.Tests.Fakes;

public sealed class FakeAudioClock : IAudioClock
{
    public DateTimeOffset UtcNow { get; set; } = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);
    public long TimestampTicks { get; set; }
    public double TicksPerMillisecond { get; set; } = 1.0;

    public double ElapsedMilliseconds(long startTicks) => (TimestampTicks - startTicks) / TicksPerMillisecond;
}

public sealed class FakeAudioDeviceService : IAudioDeviceService
{
    private readonly List<AudioDeviceInfo> _devices = [];

    public void AddDevice(AudioDeviceInfo device) => _devices.Add(device);

    public IReadOnlyList<AudioDeviceInfo> EnumerateDevices(AudioDeviceFlow flow) =>
        _devices.Where(d => d.Flow == flow).ToList();

    public AudioDeviceInfo? GetDeviceById(string endpointId) =>
        _devices.FirstOrDefault(d => string.Equals(d.EndpointId, endpointId, StringComparison.Ordinal));
}

public sealed class FakeAudioSession : IAudioSession
{
    private readonly SessionStateMachine _sm = new();

    public EngineState State => _sm.EngineState;
    public RecordState RecordState => _sm.RecordState;
    public QuickCheckState QuickCheckState => _sm.QuickCheckState;
    public bool MasterMute => _sm.MasterMute;
    public AudioErrorCode LastError => _sm.LastError;
    public string? LastErrorMessage => _sm.LastErrorMessage;
    public MeterSnapshot CurrentMeter { get; private set; } = MeterSnapshot.Silent;

    public Task<bool> StartAsync(AppSettings settings, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested || !_sm.TryBeginStart(out var gen))
        {
            return Task.FromResult(false);
        }

        if (string.IsNullOrWhiteSpace(settings.InputEndpointId))
        {
            _sm.Fail(AudioErrorCode.DeviceMissing, "Missing input device.");
            return Task.FromResult(false);
        }

        return Task.FromResult(_sm.TryCompleteStart(gen));
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        if (_sm.TryBeginStop())
        {
            CurrentMeter = MeterSnapshot.Silent;
            _sm.CompleteStop();
        }
        return Task.CompletedTask;
    }

    public void SetMasterMute(bool muted) => _sm.SetMasterMute(muted);

    public void Dispose()
    {
        if (_sm.TryBeginStop())
        {
            _sm.CompleteStop();
        }
    }
}

public sealed class FakeAudioSink : IAudioSink
{
    private readonly List<float> _written = [];
    public IReadOnlyList<float> WrittenSamples => _written;
    public long TotalSamplesWritten => _written.Count;
    public int FlushCount { get; private set; }

    public void Write(ReadOnlySpan<float> samples)
    {
        foreach (var s in samples)
        {
            _written.Add(s);
        }
    }

    public void Flush() => FlushCount++;

    public void Dispose() => _written.Clear();
}
