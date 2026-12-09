using System.Runtime.InteropServices;
using System.Text;

namespace MyToolkit.Platforms.Windows;

/// <summary>Raw Win32 <c>ITaskbarList3</c> interop for the taskbar thumbnail toolbar (the row of
/// buttons Explorer shows when you hover the app's taskbar icon) — no managed wrapper for this exists
/// in .NET/WinUI, unlike Android's notification APIs.</summary>
public sealed class TaskbarThumbButtons : IDisposable
{
    private const int WM_COMMAND = 0x0111;
    private const int THBN_CLICKED = 0x1800;
    private const int GWLP_WNDPROC = -4;

    [Flags]
    private enum ThumbButtonMask : uint
    {
        Bitmap = 0x1,
        Icon = 0x2,
        Tooltip = 0x4,
        Flags = 0x8,
    }

    [Flags]
    public enum ThumbButtonFlags : uint
    {
        Enabled = 0,
        Disabled = 0x1,
        DismissOnClick = 0x2,
        NoBackground = 0x4,
        Hidden = 0x8,
        NonInteractive = 0x10,
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ThumbButton
    {
        public ThumbButtonMask Mask;
        public uint Id;
        public uint Bitmap;
        public IntPtr Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string Tip;
        public ThumbButtonFlags Flags;
    }

    [ComImport]
    [Guid("EA1AFB91-9E28-4B86-90E9-9E9F8A5EEFAF")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ITaskbarList3
    {
        // ITaskbarList
        void HrInit();
        void AddTab(IntPtr hwnd);
        void DeleteTab(IntPtr hwnd);
        void ActivateTab(IntPtr hwnd);
        void SetActiveAlt(IntPtr hwnd);

        // ITaskbarList2
        void MarkFullscreenWindow(IntPtr hwnd, [MarshalAs(UnmanagedType.Bool)] bool fullscreen);

        // ITaskbarList3
        void SetProgressValue(IntPtr hwnd, ulong completed, ulong total);
        void SetProgressState(IntPtr hwnd, int flags);
        void RegisterTab(IntPtr tabHwnd, IntPtr mdiHwnd);
        void UnregisterTab(IntPtr tabHwnd);
        void SetTabOrder(IntPtr tabHwnd, IntPtr insertBeforeHwnd);
        void SetTabActive(IntPtr tabHwnd, IntPtr mdiHwnd, uint reserved);
        void ThumbBarAddButtons(IntPtr hwnd, uint count, [MarshalAs(UnmanagedType.LPArray)] ThumbButton[] buttons);
        void ThumbBarUpdateButtons(IntPtr hwnd, uint count, [MarshalAs(UnmanagedType.LPArray)] ThumbButton[] buttons);
        void ThumbBarSetImageList(IntPtr hwnd, IntPtr imageList);
        void SetOverlayIcon(IntPtr hwnd, IntPtr icon, [MarshalAs(UnmanagedType.LPWStr)] string? description);
        void SetThumbnailTooltip(IntPtr hwnd, [MarshalAs(UnmanagedType.LPWStr)] string? tip);
        void SetThumbnailClip(IntPtr hwnd, IntPtr rect);
    }

    [ComImport]
    [Guid("56FDF344-FD6D-11D0-958A-006097C9A090")]
    private class TaskbarListCoClass;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessage(string message);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr newProc);

    [DllImport("user32.dll")]
    private static extern IntPtr CallWindowProc(IntPtr prevProc, IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    private delegate IntPtr WndProcDelegate(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    private readonly IntPtr _hwnd;
    private readonly ITaskbarList3 _taskbarList;
    private readonly uint _taskbarButtonCreatedMessage;
    private readonly WndProcDelegate _wndProcDelegate;
    private readonly IntPtr _previousWndProc;
    private bool _buttonsAdded;

    public event Action<uint>? ButtonClicked;

    public TaskbarThumbButtons(IntPtr hwnd)
    {
        _hwnd = hwnd;
        _taskbarList = (ITaskbarList3)new TaskbarListCoClass();
        _taskbarList.HrInit();
        _taskbarButtonCreatedMessage = RegisterWindowMessage("TaskbarButtonCreated");

        // Subclass the window ourselves — WinUI's Window offers no message-hook API, and
        // ThumbBarAddButtons only works, and click notifications only arrive, via WM_COMMAND on this HWND.
        _wndProcDelegate = WndProc;
        _previousWndProc = SetWindowLongPtr(_hwnd, GWLP_WNDPROC, Marshal.GetFunctionPointerForDelegate(_wndProcDelegate));
    }

    private IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == _taskbarButtonCreatedMessage)
        {
            // Per MSDN: ThumbBarAddButtons must be called exactly once, and only after this message arrives.
            _buttonsAdded = false;
        }
        else if (msg == WM_COMMAND)
        {
            var raw = wParam.ToInt64();
            var id = (uint)(raw & 0xFFFF);
            var notification = (raw >> 16) & 0xFFFF;
            if (notification == THBN_CLICKED)
                ButtonClicked?.Invoke(id);
        }

        return CallWindowProc(_previousWndProc, hwnd, msg, wParam, lParam);
    }

    /// <summary>Registers the fixed set of buttons (add once) or refreshes their icons/tooltips/enabled state (every call after).</summary>
    public void SetButtons(IReadOnlyList<(uint Id, IntPtr Icon, string Tip, bool Enabled)> buttons)
    {
        var native = new ThumbButton[buttons.Count];
        for (var i = 0; i < buttons.Count; i++)
        {
            var (id, icon, tip, enabled) = buttons[i];
            native[i] = new ThumbButton
            {
                Mask = ThumbButtonMask.Icon | ThumbButtonMask.Tooltip | ThumbButtonMask.Flags,
                Id = id,
                Icon = icon,
                Tip = tip,
                Flags = enabled ? ThumbButtonFlags.Enabled : ThumbButtonFlags.Disabled,
            };
        }

        if (!_buttonsAdded)
        {
            _taskbarList.ThumbBarAddButtons(_hwnd, (uint)native.Length, native);
            _buttonsAdded = true;
        }
        else
        {
            _taskbarList.ThumbBarUpdateButtons(_hwnd, (uint)native.Length, native);
        }
    }

    public void Dispose()
    {
        if (_previousWndProc != IntPtr.Zero)
            SetWindowLongPtr(_hwnd, GWLP_WNDPROC, _previousWndProc);

        Marshal.ReleaseComObject(_taskbarList);
    }
}
