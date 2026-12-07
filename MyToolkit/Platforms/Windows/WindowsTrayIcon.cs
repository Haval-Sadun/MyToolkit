using MyToolkit.Services;
using MyToolkit.Logging;
using System.Runtime.InteropServices;

namespace MyToolkit.Platforms.Windows;

/// <summary>One line of a <see cref="WindowsTrayIcon"/> menu: <paramref name="Id"/> (above 0) comes back when it is picked; a null <paramref name="Text"/> is a separator.</summary>
public sealed record TrayMenuItem(uint Id, string? Text)
{
    public static TrayMenuItem Separator { get; } = new(0, null);
}

/// <summary>A notification-area icon (the exe's own icon): click, double-click and a right-click menu the app describes. The window's message procedure is subclassed to receive them; <see cref="Dispose"/> removes the icon.</summary>
public sealed class WindowsTrayIcon : IDisposable
{
    private const int GWLP_WNDPROC = -4;
    private const uint WM_TRAY = 0x8001;
    private const uint WM_LBUTTONUP = 0x0202;
    private const uint WM_LBUTTONDBLCLK = 0x0203;
    private const uint WM_RBUTTONUP = 0x0205;
    private const uint NIM_ADD = 0, NIM_MODIFY = 1, NIM_DELETE = 2;
    private const uint NIF_MESSAGE = 1, NIF_ICON = 2, NIF_TIP = 4;
    private const uint MF_STRING = 0, MF_SEPARATOR = 0x800;
    private const uint TPM_RETURNCMD = 0x100, TPM_RIGHTBUTTON = 2;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIconData
    {
        public uint cbSize;
        public IntPtr hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
        public uint dwState;
        public uint dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
        public uint uTimeoutOrVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
        public uint dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point { public int X; public int Y; }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool Shell_NotifyIcon(uint message, ref NotifyIconData data);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr ExtractIcon(IntPtr instance, string file, int index);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr icon);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);
    [DllImport("user32.dll")] private static extern IntPtr CallWindowProc(IntPtr previous, IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern IntPtr CreatePopupMenu();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool AppendMenu(IntPtr menu, uint flags, UIntPtr id, string? text);
    [DllImport("user32.dll")] private static extern uint TrackPopupMenu(IntPtr menu, uint flags, int x, int y, int reserved, IntPtr hwnd, IntPtr rect);
    [DllImport("user32.dll")] private static extern bool DestroyMenu(IntPtr menu);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);

    private delegate IntPtr WndProcDelegate(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);

    private readonly IntPtr _hwnd;
    private readonly IReadOnlyList<TrayMenuItem> _menu;
    private readonly Action _onClick;
    private readonly Action _onDoubleClick;
    private readonly Action<uint> _onMenuCommand;
    private readonly WndProcDelegate _wndProc;
    private readonly IntPtr _previous;
    private readonly IntPtr _icon;
    private NotifyIconData _data;
    private bool _added;
    private bool _skipNextUp;

    /// <param name="onClick">A single left click.</param>
    /// <param name="onDoubleClick">A double click.</param>
    /// <param name="onMenuCommand">The <see cref="TrayMenuItem.Id"/> picked in the menu.</param>
    public WindowsTrayIcon(IntPtr hwnd, string tip, IReadOnlyList<TrayMenuItem> menu, Action onClick, Action onDoubleClick, Action<uint> onMenuCommand, AppLogger logger)
    {
        _hwnd = hwnd;
        _menu = menu;
        _onClick = onClick;
        _onDoubleClick = onDoubleClick;
        _onMenuCommand = onMenuCommand;
        _icon = Environment.ProcessPath is { } exe ? ExtractIcon(IntPtr.Zero, exe, 0) : IntPtr.Zero;
        _wndProc = WndProc;
        _previous = SetWindowLongPtr(hwnd, GWLP_WNDPROC, Marshal.GetFunctionPointerForDelegate(_wndProc));
        _data = new NotifyIconData { cbSize = (uint)Marshal.SizeOf<NotifyIconData>(), hWnd = hwnd, uID = 1, uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP, uCallbackMessage = WM_TRAY, hIcon = _icon, szTip = Cut(tip), szInfo = string.Empty, szInfoTitle = string.Empty };
        _added = Shell_NotifyIcon(NIM_ADD, ref _data);
        logger.LogEvent("tray.added", ("ok", _added), ("icon", _icon != IntPtr.Zero), ("error", _added ? 0 : Marshal.GetLastWin32Error()), ("size", _data.cbSize));
    }

    /// <summary>What the hover tooltip says; the system cuts it at 127 characters.</summary>
    public void SetTip(string text)
    {
        if (!_added)
            return;

        _data.szTip = Cut(text);
        Shell_NotifyIcon(NIM_MODIFY, ref _data);
    }

    private static string Cut(string text) => text.Length > 127 ? text[..127] : text;

    private IntPtr WndProc(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam)
    {
        if (message == WM_TRAY)
        {
            switch ((uint)lParam.ToInt64() & 0xFFFF)
            {
                case WM_LBUTTONUP:
                    // The second release of a double-click belongs to the double-click, not to a new single click.
                    if (_skipNextUp)
                        _skipNextUp = false;
                    else
                        _onClick();

                    break;
                case WM_LBUTTONDBLCLK:
                    _skipNextUp = true;
                    _onDoubleClick();
                    break;
                case WM_RBUTTONUP:
                    if (ShowMenu() is var picked and > 0)
                        _onMenuCommand(picked);

                    break;
            }

            return IntPtr.Zero;
        }

        return CallWindowProc(_previous, hwnd, message, wParam, lParam);
    }

    private uint ShowMenu()
    {
        var menu = CreatePopupMenu();
        try
        {
            foreach (var item in _menu)
                AppendMenu(menu, item.Text is null ? MF_SEPARATOR : MF_STRING, (UIntPtr)item.Id, item.Text);

            GetCursorPos(out var point);
            // Without this the menu stays open after a click elsewhere.
            SetForegroundWindow(_hwnd);
            return TrackPopupMenu(menu, TPM_RETURNCMD | TPM_RIGHTBUTTON, point.X, point.Y, 0, _hwnd, IntPtr.Zero);
        }
        finally
        {
            DestroyMenu(menu);
        }
    }

    public void Dispose()
    {
        if (_added)
            Shell_NotifyIcon(NIM_DELETE, ref _data);

        _added = false;
        if (_icon != IntPtr.Zero)
            DestroyIcon(_icon);
    }
}
