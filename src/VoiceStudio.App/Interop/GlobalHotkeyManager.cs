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
    private const int HotkeyIdLive = 0x5653; // 'VS' Live toggle
    private const int HotkeyIdMute = 0x5654; // 'VT' Master Mute toggle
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
    private bool _isMuteRegistered;
    private bool _disposed;

    public event EventHandler? HotkeyPressed;
    public event EventHandler? MuteHotkeyPressed;

    public string? ActiveBindingLabel { get; private set; }
    public string? ActiveMuteBindingLabel { get; private set; }

    public void AttachWindow(Window window)
    {
        var helper = new WindowInteropHelper(window);
        var handle = helper.EnsureHandle();
        _hwndSource = HwndSource.FromHwnd(handle);
        _hwndSource?.AddHook(WndProc);
    }

    public static bool ValidateBindingSafety(
        HotkeyBinding? binding,
        out uint modifiers,
        out uint virtualKey,
        out string? normalizedLabel,
        out string statusMessage,
        bool isEn = false)
    {
        modifiers = ModNoRepeat;
        virtualKey = 0;
        normalizedLabel = null;

        if (binding is null || string.IsNullOrWhiteSpace(binding.Key) ||
            string.Equals(binding.Key, "None", StringComparison.OrdinalIgnoreCase))
        {
            statusMessage = isEn ? "Not set." : "Chưa đặt.";
            return true;
        }

        var hasCtrl = false;
        var hasAlt = false;
        var hasShift = false;

        foreach (var m in binding.Modifiers ?? [])
        {
            if (string.Equals(m, "Ctrl", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(m, "Control", StringComparison.OrdinalIgnoreCase))
            {
                modifiers |= ModControl;
                hasCtrl = true;
            }
            else if (string.Equals(m, "Alt", StringComparison.OrdinalIgnoreCase))
            {
                modifiers |= ModAlt;
                hasAlt = true;
            }
            else if (string.Equals(m, "Shift", StringComparison.OrdinalIgnoreCase))
            {
                modifiers |= ModShift;
                hasShift = true;
            }
        }

        var keyUpper = binding.Key.Trim().ToUpperInvariant();

        // Block dangerous / standard OS shortcuts (docs/02_UX.md)
        if (hasCtrl && !hasAlt && !hasShift && ForbiddenCtrlKeys.Contains(keyUpper))
        {
            statusMessage = isEn
                ? $"Overriding standard system shortcut Ctrl+{keyUpper} is blocked."
                : $"Ctrl+{keyUpper} là phím quen dùng ở mọi nơi, chọn phím khác nhé.";
            return false;
        }

        if (hasAlt && !hasCtrl && !hasShift && keyUpper == "F4")
        {
            statusMessage = isEn
                ? "Cannot override Windows Alt+F4 shortcut."
                : "Alt+F4 là phím đóng cửa sổ của Windows.";
            return false;
        }

        virtualKey = MapKeyToVirtualKey(keyUpper);
        if (virtualKey == 0)
        {
            statusMessage = isEn
                ? $"Unsupported hotkey key '{keyUpper}'."
                : $"Không dùng được phím {keyUpper}.";
            return false;
        }

        var parts = new List<string>();
        if (hasCtrl) parts.Add("Ctrl");
        if (hasAlt) parts.Add("Alt");
        if (hasShift) parts.Add("Shift");
        parts.Add(keyUpper);
        normalizedLabel = string.Join("+", parts);
        statusMessage = isEn
            ? $"Global hotkey active: {normalizedLabel}"
            : $"Bấm {normalizedLabel} ở bất cứ đâu.";
        return true;
    }

    public bool TryApplyBinding(HotkeyBinding? binding, out string statusMessage, bool isEn = false)
    {
        UnregisterCurrent();

        if (!ValidateBindingSafety(binding, out var mods, out var vk, out var label, out statusMessage, isEn))
        {
            return false;
        }

        if (label is null)
        {
            ActiveBindingLabel = null;
            return true;
        }

        if (!string.IsNullOrWhiteSpace(ActiveMuteBindingLabel) &&
            string.Equals(label, ActiveMuteBindingLabel, StringComparison.OrdinalIgnoreCase))
        {
            statusMessage = isEn
                ? $"'{label}' is already assigned to Global Master Mute."
                : $"{label} đang dùng để im lặng rồi.";
            return false;
        }

        if (_hwndSource is null || _hwndSource.Handle == IntPtr.Zero)
        {
            statusMessage = isEn
                ? "Window handle is not ready for hotkey registration."
                : "Chưa đặt được phím, thử lại sau một chút.";
            return false;
        }

        if (!RegisterHotKey(_hwndSource.Handle, HotkeyIdLive, mods, vk))
        {
            statusMessage = isEn
                ? $"Hotkey conflict: '{label}' is already in use by another application."
                : "Ứng dụng khác đang giữ phím này.";
            return false;
        }

        _isRegistered = true;
        ActiveBindingLabel = label;
        return true;
    }

    public bool TryApplyMuteBinding(HotkeyBinding? binding, out string statusMessage, bool isEn = false)
    {
        UnregisterMuteCurrent();

        if (!ValidateBindingSafety(binding, out var mods, out var vk, out var label, out statusMessage, isEn))
        {
            return false;
        }

        if (label is null)
        {
            ActiveMuteBindingLabel = null;
            statusMessage = isEn ? "Not set." : "Chưa đặt.";
            return true;
        }

        if (!string.IsNullOrWhiteSpace(ActiveBindingLabel) &&
            string.Equals(label, ActiveBindingLabel, StringComparison.OrdinalIgnoreCase))
        {
            statusMessage = isEn
                ? $"'{label}' is already assigned to Start/Stop Live."
                : $"{label} đang dùng để bật mic rồi.";
            return false;
        }

        if (_hwndSource is null || _hwndSource.Handle == IntPtr.Zero)
        {
            statusMessage = isEn
                ? "Window handle is not ready for hotkey registration."
                : "Chưa đặt được phím, thử lại sau một chút.";
            return false;
        }

        if (!RegisterHotKey(_hwndSource.Handle, HotkeyIdMute, mods, vk))
        {
            statusMessage = isEn
                ? $"Hotkey conflict: '{label}' is already in use by another application."
                : "Ứng dụng khác đang giữ phím này.";
            return false;
        }

        _isMuteRegistered = true;
        ActiveMuteBindingLabel = label;
        statusMessage = isEn
            ? $"Global Mute hotkey active: {label}"
            : $"Bấm {label} ở bất cứ đâu.";
        return true;
    }

    public void UnregisterCurrent()
    {
        if (_isRegistered && _hwndSource is not null && _hwndSource.Handle != IntPtr.Zero)
        {
            UnregisterHotKey(_hwndSource.Handle, HotkeyIdLive);
        }
        _isRegistered = false;
        ActiveBindingLabel = null;
    }

    public void UnregisterMuteCurrent()
    {
        if (_isMuteRegistered && _hwndSource is not null && _hwndSource.Handle != IntPtr.Zero)
        {
            UnregisterHotKey(_hwndSource.Handle, HotkeyIdMute);
        }
        _isMuteRegistered = false;
        ActiveMuteBindingLabel = null;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey)
        {
            var id = wParam.ToInt32();
            if (id == HotkeyIdLive)
            {
                handled = true;
                HotkeyPressed?.Invoke(this, EventArgs.Empty);
            }
            else if (id == HotkeyIdMute)
            {
                handled = true;
                MuteHotkeyPressed?.Invoke(this, EventArgs.Empty);
            }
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
        UnregisterMuteCurrent();
        _hwndSource?.RemoveHook(WndProc);
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}
