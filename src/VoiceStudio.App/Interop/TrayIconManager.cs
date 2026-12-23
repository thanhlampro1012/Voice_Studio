using System.Runtime.InteropServices;
using System.Windows.Controls;
using System.Windows.Interop;
using VoiceStudio.Core.Contracts;

namespace VoiceStudio.App.Interop;

/// <summary>
/// Pure Win32 Shell_NotifyIconW system tray adapter without pulling System.Windows.Forms (ADR-001).
/// Dynamically renders crisp 16x16 ARGB status icons (OFF, LIVE, MUTED, RECORDING) and cleans up GDI handles.
/// </summary>
public sealed class TrayIconManager : IDisposable
{
    private const int WmUserTray = 0x0400 + 42;
    private const int WmLButtonUp = 0x0202;
    private const int WmLButtonDblClk = 0x0203;
    private const int WmRButtonUp = 0x0205;
    private const int WmContextMenu = 0x007B;

    private const uint NimAdd = 0x00000000;
    private const uint NimModify = 0x00000001;
    private const uint NimDelete = 0x00000002;

    private const uint NifMessage = 0x00000001;
    private const uint NifIcon = 0x00000002;
    private const uint NifTip = 0x00000004;

    private HwndSource? _messageWindow;
    private IntPtr _currentIconHandle;
    private ContextMenu? _contextMenu;
    private uint _wmTaskbarCreated;
    private string _lastTooltip = "Voice Studio: mic đang tắt";
    private bool _added;
    private bool _disposed;

    public event EventHandler? OpenRequested;

    public void Initialize(ContextMenu contextMenu)
    {
        if (_disposed || _added)
        {
            return;
        }

        _contextMenu = contextMenu;
        _wmTaskbarCreated = RegisterWindowMessageW("TaskbarCreated");
        var parameters = new HwndSourceParameters("VoiceStudioTrayMessageWindow")
        {
            Width = 0,
            Height = 0,
            PositionX = 0,
            PositionY = 0,
            WindowStyle = 0
        };

        _messageWindow = new HwndSource(parameters);
        _messageWindow.AddHook(WndProc);

        _currentIconHandle = CreateStatusIconHandle(0xFF6B7584); // Slate OFF
        var data = CreateNotifyData(NifMessage | NifIcon | NifTip, "Voice Studio: mic đang tắt");
        _added = Shell_NotifyIconW(NimAdd, ref data);
    }

    public void UpdateState(EngineState engineState, RecordState recordState, bool masterMute)
    {
        if (_disposed || !_added || _messageWindow is null)
        {
            return;
        }

        uint argbColor;
        string statusTip;

        if (recordState == RecordState.Recording)
        {
            argbColor = 0xFFE5534B; // Studio Record Red
            statusTip = masterMute ? "Voice Studio: đang ghi, đang im lặng" : "Voice Studio: đang ghi";
        }
        else if (masterMute && engineState == EngineState.Live)
        {
            argbColor = 0xFFE5A93C; // Warning Amber Muted
            statusTip = "Voice Studio: đang im lặng";
        }
        else if (engineState == EngineState.Live)
        {
            argbColor = 0xFF2FA37C; // mic đang bật
            statusTip = "Voice Studio: mic đang bật";
        }
        else if (engineState == EngineState.Error)
        {
            argbColor = 0xFFE5534B;
            statusTip = "Voice Studio: có lỗi, mic đã tắt";
        }
        else
        {
            argbColor = 0xFF6B7584; // Neutral Slate Off
            statusTip = "Voice Studio: mic đang tắt";
        }

        var nextIcon = CreateStatusIconHandle(argbColor);
        var oldIcon = _currentIconHandle;
        _currentIconHandle = nextIcon;
        _lastTooltip = statusTip;

        var data = CreateNotifyData(NifIcon | NifTip, statusTip);
        Shell_NotifyIconW(NimModify, ref data);

        if (oldIcon != IntPtr.Zero)
        {
            DestroyIcon(oldIcon);
        }
    }

    private NotifyIconDataW CreateNotifyData(uint flags, string tooltip)
    {
        var tip = tooltip.Length > 120 ? tooltip[..120] : tooltip;
        return new NotifyIconDataW
        {
            cbSize = (uint)Marshal.SizeOf<NotifyIconDataW>(),
            hWnd = _messageWindow?.Handle ?? IntPtr.Zero,
            uID = 1,
            uFlags = flags,
            uCallbackMessage = WmUserTray,
            hIcon = _currentIconHandle,
            szTip = tip
        };
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmUserTray)
        {
            var eventId = (int)(lParam.ToInt64() & 0xFFFF);
            if (eventId is WmLButtonUp or WmLButtonDblClk)
            {
                handled = true;
                OpenRequested?.Invoke(this, EventArgs.Empty);
            }
            else if (eventId is WmRButtonUp or WmContextMenu)
            {
                handled = true;
                if (_contextMenu is not null && _messageWindow is not null)
                {
                    SetForegroundWindow(_messageWindow.Handle);
                    _contextMenu.IsOpen = true;
                }
            }
        }
        else if (_wmTaskbarCreated != 0 && (uint)msg == _wmTaskbarCreated && _added && !_disposed)
        {
            // Automatically restore tray icon if Windows explorer.exe restarts
            var data = CreateNotifyData(NifMessage | NifIcon | NifTip, _lastTooltip);
            Shell_NotifyIconW(NimAdd, ref data);
        }
        return IntPtr.Zero;
    }

    private static IntPtr CreateStatusIconHandle(uint badgeArgb)
    {
        const int size = 16;
        var bmi = new BitmapInfoHeader
        {
            biSize = (uint)Marshal.SizeOf<BitmapInfoHeader>(),
            biWidth = size,
            biHeight = -size, // top-down DIB
            biPlanes = 1,
            biBitCount = 32,
            biCompression = 0
        };

        var hdc = GetDC(IntPtr.Zero);
        var hColorBmp = CreateDIBSection(hdc, ref bmi, 0, out var bitsPtr, IntPtr.Zero, 0);
        var hMaskBmp = CreateBitmap(size, size, 1, 1, IntPtr.Zero);
        ReleaseDC(IntPtr.Zero, hdc);

        if (hColorBmp == IntPtr.Zero || bitsPtr == IntPtr.Zero)
        {
            if (hColorBmp != IntPtr.Zero) DeleteObject(hColorBmp);
            if (hMaskBmp != IntPtr.Zero) DeleteObject(hMaskBmp);
            return IntPtr.Zero;
        }

        // Draw crisp rounded studio tile with status core circle
        var pixels = new int[size * size];
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var dx = x - 7.5;
                var dy = y - 7.5;
                var dist = Math.Sqrt((dx * dx) + (dy * dy));
                if (dist <= 4.4)
                {
                    pixels[(y * size) + x] = unchecked((int)badgeArgb);
                }
                else if (dist <= 7.2)
                {
                    pixels[(y * size) + x] = unchecked((int)0xFF202328);
                }
                else
                {
                    pixels[(y * size) + x] = 0x00000000;
                }
            }
        }

        Marshal.Copy(pixels, 0, bitsPtr, pixels.Length);

        var iconInfo = new IconInfo
        {
            fIcon = true,
            xHotspot = 0,
            yHotspot = 0,
            hbmMask = hMaskBmp,
            hbmColor = hColorBmp
        };

        var hIcon = CreateIconIndirect(ref iconInfo);
        DeleteObject(hColorBmp);
        DeleteObject(hMaskBmp);
        return hIcon;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_added && _messageWindow is not null)
        {
            var data = CreateNotifyData(0, string.Empty);
            Shell_NotifyIconW(NimDelete, ref data);
            _added = false;
        }

        if (_currentIconHandle != IntPtr.Zero)
        {
            DestroyIcon(_currentIconHandle);
            _currentIconHandle = IntPtr.Zero;
        }

        if (_messageWindow is not null)
        {
            _messageWindow.RemoveHook(WndProc);
            _messageWindow.Dispose();
            _messageWindow = null;
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIconDataW
    {
        public uint cbSize;
        public IntPtr hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szTip;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public uint biSize;
        public int biWidth;
        public int biHeight;
        public ushort biPlanes;
        public ushort biBitCount;
        public uint biCompression;
        public uint biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public uint biClrUsed;
        public uint biClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IconInfo
    {
        [MarshalAs(UnmanagedType.Bool)]
        public bool fIcon;
        public uint xHotspot;
        public uint yHotspot;
        public IntPtr hbmMask;
        public IntPtr hbmColor;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Shell_NotifyIconW(uint dwMessage, ref NotifyIconDataW lpData);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessageW(string lpString);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr CreateIconIndirect(ref IconInfo piconinfo);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BitmapInfoHeader pbmi, uint usage, out IntPtr ppvBits, IntPtr hSection, uint offset);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr CreateBitmap(int nWidth, int nHeight, uint nPlanes, uint nBitCount, IntPtr lpBits);

    [DllImport("gdi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(IntPtr hObject);
}
