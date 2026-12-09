using System.Threading;

namespace VoiceStudio.App;

/// <summary>
/// Per-user single-instance guard (SYS-02). Never creates system-wide admin locks.
/// </summary>
public sealed class SingleInstanceGuard : IDisposable
{
    public const string MutexName = @"Local\VoiceStudio_SingleInstance_v1";

    private Mutex? _mutex;
    private bool _ownsMutex;

    public bool IsPrimaryInstance { get; private set; }

    public bool TryAcquire(string? customMutexName = null)
    {
        if (_mutex is not null)
        {
            return IsPrimaryInstance;
        }

        _mutex = new Mutex(initiallyOwned: true, customMutexName ?? MutexName, out var createdNew);
        _ownsMutex = createdNew;
        IsPrimaryInstance = createdNew;
        return createdNew;
    }

    public void Dispose()
    {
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
