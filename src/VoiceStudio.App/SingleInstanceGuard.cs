using System.Threading;

namespace VoiceStudio.App;

/// <summary>
/// Per-user single-instance guard (SYS-02). Never creates system-wide admin locks.
/// </summary>
public sealed class SingleInstanceGuard : IDisposable
{
    public const string MutexName = @"Local\VoiceStudio_SingleInstance_v1";
    public const string ActivateEventName = @"Local\VoiceStudio_ActivateWindow_v1";

    private Mutex? _mutex;
    private EventWaitHandle? _activateEvent;
    private RegisteredWaitHandle? _registeredWait;
    private bool _ownsMutex;

    public event EventHandler? SecondInstanceSignaled;

    public bool IsPrimaryInstance { get; private set; }

    public bool TryAcquire(string? customMutexName = null, string? customEventName = null)
    {
        if (_mutex is not null)
        {
            return IsPrimaryInstance;
        }

        _mutex = new Mutex(initiallyOwned: true, customMutexName ?? MutexName, out var createdNew);
        _ownsMutex = createdNew;
        IsPrimaryInstance = createdNew;

        if (createdNew)
        {
            try
            {
                _activateEvent = new EventWaitHandle(
                    initialState: false,
                    mode: EventResetMode.AutoReset,
                    name: customEventName ?? ActivateEventName);
                _registeredWait = ThreadPool.RegisterWaitForSingleObject(
                    _activateEvent,
                    (_, timedOut) =>
                    {
                        if (!timedOut)
                        {
                            SecondInstanceSignaled?.Invoke(this, EventArgs.Empty);
                        }
                    },
                    state: null,
                    millisecondsTimeOutInterval: -1,
                    executeOnlyOnce: false);
            }
            catch (WaitHandleCannotBeOpenedException)
            {
                // Non-fatal: single-instance mutex still protects hardware ownership.
            }
        }

        return createdNew;
    }

    public static bool TrySignalExistingInstance(string? customEventName = null)
    {
        try
        {
            if (EventWaitHandle.TryOpenExisting(customEventName ?? ActivateEventName, out var existing))
            {
                using (existing)
                {
                    return existing.Set();
                }
            }
        }
        catch (Exception)
        {
            // Ignore cross-process race during primary shutdown.
        }

        return false;
    }

    public void Dispose()
    {
        if (_registeredWait is not null && _activateEvent is not null)
        {
            _registeredWait.Unregister(_activateEvent);
            _registeredWait = null;
        }

        _activateEvent?.Dispose();
        _activateEvent = null;

        if (_mutex is null)
        {
            return;
        }

        if (_ownsMutex)
        {
            try
            {
                _mutex.ReleaseMutex();
            }
            catch (ApplicationException)
            {
                // Ignore if already released on shutdown.
            }
        }

        _mutex.Dispose();
        _mutex = null;
        _ownsMutex = false;
    }
}
