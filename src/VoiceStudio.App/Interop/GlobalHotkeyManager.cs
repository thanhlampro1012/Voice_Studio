using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using VoiceStudio.Core.Contracts;

namespace VoiceStudio.App.Interop;

/// <summary>
/// Zero-dependency Win32 Global Hotkey manager (RegisterHotKey / UnregisterHotKey).
/// Rejects common system/editor shortcuts (Ctrl+C/V/X/Z/A/S, Alt+F4) per docs/02_UX.md.
/// </summary>
public sealed class GlobalHotkeyManager : IDisposable
{
    private const int HotkeyId = 0x5653; // 'VS'
    private const int WmHotkey = 0x0312;

    private const uint ModAlt = 0x0001;
    private const uint ModControl = 0x0002;
    private const uint ModShift = 0x0004;
    private const uint ModNoRepeat = 0x4000;

    private static readonly HashSet<string> ForbiddenCtrlKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "C", "V", "X", "Z", "Y", "A", "S", "O", "P", "F", "W", "Q", "N", "T"
    };

    private HwndSource? _hwndSource;
    private bool _isRegistered;
    private bool _disposed;

    public event EventHandler? HotkeyPressed;

    public string? ActiveBindingLabel { get; private set; }

    public void AttachWindow(Window window)
    {
        var helper = new WindowInteropHelper(window);
        var handle = helper.EnsureHandle();
        _hwndSource = HwndSource.FromHwnd(handle);
        _hwndSource?.AddHook(WndProc);
    }

    public bool TryApplyBinding(HotkeyBinding? binding, out string statusMessage)
    {
        UnregisterCurrent();

        if (binding is null || string.IsNullOrWhiteSpace(binding.Key) ||
            string.Equals(binding.Key, "None", StringComparison.OrdinalIgnoreCase))
        {
            ActiveBindingLabel = null;
            statusMessage = "Phím tắt toàn cục: Đang tắt.";
            return true;
        }

        if (_hwndSource is null || _hwndSource.Handle == IntPtr.Zero)
        {
            statusMessage = "Cửa sổ chưa sẵn sàng để đăng ký phím tắt.";
            return false;
        }

        var mods = ModNoRepeat;
        var hasCtrl = false;
        var hasAlt = false;
        var hasShift = false;

        foreach (var m in binding.Modifiers ?? [])
        {
            if (string.Equals(m, "Ctrl", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(m, "Control", StringComparison.OrdinalIgnoreCase))
            {
                mods |= ModControl;
                hasCtrl = true;
            }
            else if (string.Equals(m, "Alt", StringComparison.OrdinalIgnoreCase))
            {
                mods |= ModAlt;
                hasAlt = true;
            }
            else if (string.Equals(m, "Shift", StringComparison.OrdinalIgnoreCase))
            {
                mods |= ModShift;
                hasShift = true;
            }
        }

        var keyUpper = binding.Key.Trim().ToUpperInvariant();

        // Block dangerous / standard OS shortcuts (docs/02_UX.md)
        if (hasCtrl && !hasAlt && !hasShift && ForbiddenCtrlKeys.Contains(keyUpper))
        {
            statusMessage = $"Không cho phép ghi đè phím tắt hệ thống thông dụng Ctrl+{keyUpper}.";
            return false;
        }

        if (hasAlt && !hasCtrl && !hasShift && keyUpper == "F4")
        {
            statusMessage = "Không thể chiếm phím tắt Alt+F4 của Windows.";
            return false;
        }

        var vk = MapKeyToVirtualKey(keyUpper);
        if (vk == 0)
        {
            statusMessage = $"Phím '{keyUpper}' không hợp lệ.";
            return false;
        }

        if (!RegisterHotKey(_hwndSource.Handle, HotkeyId, mods, vk))
        {
            statusMessage = $"Xung đột phím tắt: Tổ hợp phím này đang được ứng dụng khác chiếm giữ.";
            return false;
        }

        _isRegistered = true;
        var parts = new List<string>();
        if (hasCtrl) parts.Add("Ctrl");
        if (hasAlt) parts.Add("Alt");
        if (hasShift) parts.Add("Shift");
        parts.Add(keyUpper);
        ActiveBindingLabel = string.Join("+", parts);
        statusMessage = $"Đã bật phím tắt toàn cục: {ActiveBindingLabel}";
        return true;
    }

    public void UnregisterCurrent()
    {
        if (_isRegistered && _hwndSource is not null && _hwndSource.Handle != IntPtr.Zero)
        {
            UnregisterHotKey(_hwndSource.Handle, HotkeyId);
        }
        _isRegistered = false;
        ActiveBindingLabel = null;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey && wParam.ToInt32() == HotkeyId)
        {
            handled = true;
            HotkeyPressed?.Invoke(this, EventArgs.Empty);
        }
        return IntPtr.Zero;
    }

    private static uint MapKeyToVirtualKey(string key) => key switch
    {
        "F7" => 0x76,
        "F8" => 0x77,
        "F9" => 0x78,
        "F10" => 0x79,
        "F11" => 0x7A,
        "F12" => 0x7B,
        { Length: 1 } when key[0] is >= 'A' and <= 'Z' => key[0],
        { Length: 1 } when key[0] is >= '0' and <= '9' => key[0],
        _ => 0
    };

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        UnregisterCurrent();
        _hwndSource?.RemoveHook(WndProc);
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}
