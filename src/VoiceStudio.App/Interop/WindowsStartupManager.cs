using Microsoft.Win32;

namespace VoiceStudio.App.Interop;

/// <summary>
/// Non-admin per-user Windows Startup manager using HKCU\Software\Microsoft\Windows\CurrentVersion\Run (docs/07_RELEASE.md).
/// </summary>
public static class WindowsStartupManager
{
    private const string RunRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppValueName = "VoiceStudio";

    public static bool IsRegistered()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, writable: false);
            var val = key?.GetValue(AppValueName) as string;
            return !string.IsNullOrWhiteSpace(val);
        }
        catch
        {
            return false;
        }
    }

    public static bool TrySetStartup(bool enable, out string? error)
    {
        error = null;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, writable: true);
            if (key is null)
            {
                error = "Không thể truy cập khóa Registry khởi động của người dùng hiện tại.";
                return false;
            }

            if (enable)
            {
                var exePath = Environment.ProcessPath;
                if (string.IsNullOrWhiteSpace(exePath))
                {
                    error = "Không xác định được đường dẫn thực thi của ứng dụng.";
                    return false;
                }

                key.SetValue(AppValueName, $"\"{exePath}\"");
            }
            else
            {
                if (key.GetValue(AppValueName) is not null)
                {
                    key.DeleteValue(AppValueName, throwOnMissingValue: false);
                }
            }

            return true;
        }
        catch (Exception ex)
        {
            error = $"Không thể cập nhật cài đặt khởi động cùng Windows: {ex.Message}";
            return false;
        }
    }
}
