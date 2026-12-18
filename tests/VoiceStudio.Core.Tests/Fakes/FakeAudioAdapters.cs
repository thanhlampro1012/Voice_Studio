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

    public event EventHandler<DeviceChangeNotification>? DeviceChanged;

    public void AddDevice(AudioDeviceInfo device) => _devices.Add(device);

    public void SimulateDeviceChange(DeviceChangeNotification notification) =>
        DeviceChanged?.Invoke(this, notification);

    public IReadOnlyList<AudioDeviceInfo> EnumerateDevices(AudioDeviceFlow flow) =>
        _devices.Where(d => d.Flow == flow).ToList();

    public AudioDeviceInfo? GetDeviceById(string endpointId) =>
        _devices.FirstOrDefault(d => string.Equals(d.EndpointId, endpointId, StringComparison.Ordinal));

    public void StartWatching()
    {
    }

    public void StopWatching()
    {
    }

    public void Dispose()
    {
    }
}

public sealed class FakeAudioSession : IAudioSession
{
    private readonly SessionStateMachine _sm = new();
    private bool _micMute;

    public event EventHandler? StateChanged;

    public EngineState State => _sm.EngineState;
    public RecordState RecordState => _sm.RecordState;
    public QuickCheckState QuickCheckState => _sm.QuickCheckState;
    public bool MasterMute => _sm.MasterMute;
    public bool MicMute => _micMute;
    public AudioErrorCode LastError => _sm.LastError;
    public string? LastErrorMessage => _sm.LastErrorMessage;
    public MeterSnapshot CurrentMeter { get; private set; } = MeterSnapshot.Silent;
    public PitchTelemetry CurrentPitch => PitchTelemetry.Inactive;
    public AudioFormatInfo? NegotiatedInputFormat => null;
    public AudioFormatInfo? NegotiatedMonitorFormat => null;
    public AudioFormatInfo? NegotiatedCableFormat => null;

    public Task<bool> StartAsync(AppSettings settings, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested || !_sm.TryBeginStart(out var gen))
        {
            return Task.FromResult(false);
        }

        if (string.IsNullOrWhiteSpace(settings.InputEndpointId))
        {
            _sm.Fail(AudioErrorCode.DeviceMissing, "Missing input device.");
            StateChanged?.Invoke(this, EventArgs.Empty);
            return Task.FromResult(false);
        }

        var ok = _sm.TryCompleteStart(gen);
        StateChanged?.Invoke(this, EventArgs.Empty);
        return Task.FromResult(ok);
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        if (_sm.TryBeginStop())
        {
            CurrentMeter = MeterSnapshot.Silent;
            _sm.CompleteStop();
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
        return Task.CompletedTask;
    }

    public async Task<bool> RebindRoutesIfLiveAsync(AppSettings settings, CancellationToken cancellationToken)
    {
        if (State != EngineState.Live)
        {
            return true;
        }

        if (!string.IsNullOrWhiteSpace(settings.MonitorEndpointId) &&
            settings.MonitorEndpointId == settings.VirtualRenderEndpointId &&
            settings.MonitorEnabled && settings.VirtualRouteEnabled)
        {
            _sm.Fail(AudioErrorCode.RouteLoop, "Duplicate monitor and cable endpoint.");
            StateChanged?.Invoke(this, EventArgs.Empty);
            return false;
        }

        await StopAsync(cancellationToken);
        return await StartAsync(settings, cancellationToken);
    }

    public void UpdateSettings(AppSettings settings)
    {
    }

    public void SetMasterMute(bool muted)
    {
        _sm.SetMasterMute(muted);
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public void SetMicMute(bool muted)
    {
        _micMute = muted;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public void SetBypass(bool bypass)
    {
    }

    public void ResetClipCounter()
    {
        CurrentMeter = CurrentMeter with { ClipCount = 0 };
    }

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
