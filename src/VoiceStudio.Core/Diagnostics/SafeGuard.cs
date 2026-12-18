using System.Runtime.InteropServices;
using VoiceStudio.Core.Interfaces;

namespace VoiceStudio.Core.Diagnostics;

/// <summary>
/// Explicit, typed resource cleanup helpers replacing bare catch blocks (AGENTS.md invariant).
/// Silently absorbs expected idempotent disposal exceptions (ObjectDisposedException) while logging unexpected I/O or COM faults.
/// </summary>
public static class SafeGuard
{
    public static void TryCancel(CancellationTokenSource? cts)
    {
        if (cts is null)
        {
            return;
        }

        try
        {
            cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Expected if token source was already disposed during concurrent shutdown.
        }
        catch (AggregateException ex)
        {
            // Cancellation callbacks should not abort cleanup.
            _ = ex.Message;
        }
    }

    public static async Task TryCancelAsync(CancellationTokenSource? cts)
    {
        if (cts is null)
        {
            return;
        }

        try
        {
            await cts.CancelAsync().ConfigureAwait(false);
        }
        catch (ObjectDisposedException)
        {
        }
    }

    public static void TryDispose(IDisposable? resource, IAppLogger? logger = null, string? context = null)
    {
        if (resource is null)
        {
            return;
        }

        try
        {
            resource.Dispose();
        }
        catch (ObjectDisposedException)
        {
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or IOException)
        {
            logger?.Warn($"Non-fatal cleanup warning ({context ?? resource.GetType().Name}): {ex.Message}");
        }
    }

    public static void TryHardwareStop(Action? stopAction, IAppLogger? logger = null, string? context = null)
    {
        if (stopAction is null)
        {
            return;
        }

        try
        {
            stopAction();
        }
        catch (ObjectDisposedException)
        {
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or IOException)
        {
            logger?.Warn($"Hardware stop notice ({context ?? "device"}): {ex.Message}");
        }
    }

    public static void TryDeleteFile(string? path, IAppLogger? logger = null)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return;
        }

        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger?.Warn($"Could not delete temporary file '{Path.GetFileName(path)}': {ex.Message}");
        }
    }
}
