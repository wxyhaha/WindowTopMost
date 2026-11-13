using System.Runtime.InteropServices;
using System.Text;

namespace WindowTopMost.NativeMethods;

// ============================================================
// 本文件集中管理所有 Win32 API 的 P/Invoke 声明、常量与结构体。
// 使用传统 DllImport（兼容所有封送类型，无需 AllowUnsafeBlocks）。
// ============================================================

#region Constants

/// <summary>
/// 窗口置顶相关的 Z-Order 常量。
/// </summary>
internal static class HWND
{
    public static readonly IntPtr TOPMOST = new(-1);
    public static readonly IntPtr NOTOPMOST = new(-2);
    public static readonly IntPtr TOP = new(0);
    public static readonly IntPtr BOTTOM = new(1);
}

/// <summary>
/// 扩展窗口样式常量。
/// </summary>
[Flags]
internal enum ExtendedWindowStyles : uint
{
    WS_EX_TOOLWINDOW = 0x00000080,
    WS_EX_TRANSPARENT = 0x00000020,
    WS_EX_LAYERED = 0x00080000,
    WS_EX_NOACTIVATE = 0x08000000,
    WS_EX_TOPMOST = 0x00000008,
}

/// <summary>
/// 窗口样式常量。
/// </summary>
[Flags]
internal enum WindowStyles : uint
{
    WS_POPUP = 0x80000000u,
    WS_VISIBLE = 0x10000000,
    WS_DISABLED = 0x08000000,
    WS_CLIPCHILDREN = 0x02000000,
    WS_CLIPSIBLINGS = 0x04000000,
}

/// <summary>
/// SetWindowPos 标志位。
/// </summary>
[Flags]
internal enum SetWindowPosFlags : uint
{
    SWP_NOSIZE = 0x0001,
    SWP_NOMOVE = 0x0002,
    SWP_NOZORDER = 0x0004,
    SWP_NOREDRAW = 0x0008,
    SWP_NOACTIVATE = 0x0010,
    SWP_FRAMECHANGED = 0x0020,
    SWP_SHOWWINDOW = 0x0040,
    SWP_NOOWNERZORDER = 0x0200,
    SWP_ASYNCWINDOWPOS = 0x4000,
}

/// <summary>
/// 全局热键修饰键常量。
/// </summary>
[Flags]
internal enum HotkeyModifiers : uint
{
    MOD_ALT = 0x0001,
    MOD_CONTROL = 0x0002,
    MOD_SHIFT = 0x0004,
    MOD_WIN = 0x0008,
    MOD_NOREPEAT = 0x4000,
}

/// <summary>
/// WinEventHook 常量。
/// </summary>
internal static class WinEvent
{
    // ---- 对象事件 ----
    public const uint EVENT_OBJECT_LOCATIONCHANGE = 0x800B;
    public const uint EVENT_OBJECT_DESTROY = 0x8001;
    public const uint EVENT_OBJECT_HIDE = 0x8003;
    public const uint EVENT_OBJECT_SHOW = 0x8002;
    public const uint EVENT_OBJECT_CLOAKED = 0x8017;
    public const uint EVENT_OBJECT_UNCLOAKED = 0x8018;
    public const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    public const uint EVENT_SYSTEM_MINIMIZESTART = 0x0016;
    public const uint EVENT_SYSTEM_MINIMIZEEND = 0x0017;

    // ---- 系统事件（拖拽感知） ----
    /// <summary>窗口开始移动/缩放。</summary>
    public const uint EVENT_SYSTEM_MOVESIZESTART = 0x000B;
    /// <summary>窗口结束移动/缩放。</summary>
    public const uint EVENT_SYSTEM_MOVESIZEEND = 0x000C;

    public const uint WINEVENT_OUTOFCONTEXT = 0;
    public const uint WINEVENT_SKIPOWNPROCESS = 0x0004;

    public const uint OBJID_WINDOW = 0x0000;
    public const uint CHILDID_SELF = 0;
}

/// <summary>
/// Windows 消息常量。
/// </summary>
internal static class WM
{
    public const int WM_ENDSESSION = 0x0016;
    public const int WM_HOTKEY = 0x0312;
}

/// <summary>
/// DWM 窗口属性常量。
/// </summary>
internal static class DWM
{
    public const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    public const int DWMWCP_DEFAULT = 0;
    public const int DWMWCP_DONOTROUND = 1;
    public const int DWMWCP_ROUND = 2;
    public const int DWMWCP_ROUNDSMALL = 3;

    /// <summary>
    /// DwmGetWindowAttribute: 返回窗口的真实可见矩形（不含 DWM 阴影/透明缩放边框）。
    /// </summary>
    public const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
}

#endregion

#region Structures

/// <summary>
/// Win32 RECT 结构体。
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct RECT
{
    public int Left;
    public int Top;
    public int Right;
    public int Bottom;

    public readonly int Width => Right - Left;
    public readonly int Height => Bottom - Top;

    public static RECT FromXYWH(int x, int y, int w, int h) =>
        new() { Left = x, Top = y, Right = x + w, Bottom = y + h };
}

[StructLayout(LayoutKind.Sequential)]
internal struct DWM_BLURBEHIND
{
    public uint Flags;
    [MarshalAs(UnmanagedType.Bool)] public bool Enable;
    public IntPtr Region;
    [MarshalAs(UnmanagedType.Bool)] public bool TransitionOnMaximized;
}

#endregion

#region Delegates

/// <summary>
/// WinEventProc 回调委托，由 SetWinEventHook 注册。
/// </summary>
internal delegate void WinEventDelegate(
    IntPtr hWinEventHook,
    uint eventType,
    IntPtr hwnd,
    int idObject,
    int idChild,
    uint dwEventThread,
    uint dwmsEventTime);

#endregion

#region User32

internal static class User32
{
    private const string DllName = "user32.dll";

    // ---- Window API ----

    /// <summary>获取当前前台窗口句柄。</summary>
    [DllImport(DllName)]
    internal static extern IntPtr GetForegroundWindow();

    [DllImport(DllName)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetForegroundWindow(IntPtr hwnd);

    [DllImport(DllName)]
    internal static extern short GetAsyncKeyState(int virtualKey);

    [DllImport(DllName)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool IsIconic(IntPtr hwnd);

    [DllImport(DllName)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool IsZoomed(IntPtr hwnd);

    [DllImport(DllName)]
    internal static extern IntPtr GetWindow(IntPtr hwnd, uint command);

    [DllImport(DllName, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint colorKey, byte alpha, uint flags);

    /// <summary>获取窗口类名。</summary>
    [DllImport(DllName, SetLastError = true, CharSet = CharSet.Unicode)]
    internal static extern int GetClassNameW(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    /// <summary>获取窗口标题文本。</summary>
    [DllImport(DllName, SetLastError = true, CharSet = CharSet.Unicode)]
    internal static extern int GetWindowTextW(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    /// <summary>获取窗口矩形（屏幕坐标）。</summary>
    [DllImport(DllName, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    /// <summary>设置窗口位置、大小和 Z-Order。</summary>
    [DllImport(DllName, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetWindowPos(
        IntPtr hWnd,
        IntPtr hWndInsertAfter,
        int X,
        int Y,
        int cx,
        int cy,
        SetWindowPosFlags uFlags);

    /// <summary>判断窗口是否可见。</summary>
    [DllImport(DllName)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool IsWindowVisible(IntPtr hWnd);

    /// <summary>判断窗口句柄是否有效。</summary>
    [DllImport(DllName)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool IsWindow(IntPtr hWnd);

    /// <summary>获取指定窗口的线程 ID 和进程 ID。</summary>
    [DllImport(DllName, SetLastError = true)]
    internal static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    // ---- Hotkey API ----

    /// <summary>注册全局热键。</summary>
    [DllImport(DllName, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool RegisterHotKey(IntPtr hWnd, int id, HotkeyModifiers fsModifiers, uint vk);

    /// <summary>注销全局热键。</summary>
    [DllImport(DllName, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    // ---- Window Event Hook ----

    /// <summary>安装窗口事件钩子，用于跟踪窗口移动/缩放/销毁。</summary>
    [DllImport(DllName)]
    internal static extern IntPtr SetWinEventHook(
        uint eventMin,
        uint eventMax,
        IntPtr hmodWinEventProc,
        WinEventDelegate lpfnWinEventProc,
        uint idProcess,
        uint idThread,
        uint dwFlags);

    /// <summary>卸载窗口事件钩子。</summary>
    [DllImport(DllName, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool UnhookWinEvent(IntPtr hWinEventHook);

    /// <summary>获取窗口长指针值（用于获取样式）。</summary>
    [DllImport(DllName, SetLastError = true)]
    internal static extern IntPtr GetWindowLongPtrW(IntPtr hWnd, int nIndex);

    /// <summary>设置窗口显示状态。</summary>
    [DllImport(DllName, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    /// <summary>窗口长样式索引（GWL_EXSTYLE）。</summary>
    internal const int GWL_EXSTYLE = -20;
}

#endregion

#region DwmApi

internal static class DwmApi
{
    private const string DllName = "dwmapi.dll";

    [DllImport(DllName)]
    internal static extern int DwmEnableBlurBehindWindow(IntPtr hwnd, in DWM_BLURBEHIND blur);

    [DllImport(DllName)]
    internal static extern int DwmFlush();

    /// <summary>设置 DWM 窗口属性（如圆角）。</summary>
    [DllImport(DllName)]
    internal static extern int DwmSetWindowAttribute(
        IntPtr hwnd,
        int dwAttribute,
        ref int pvAttribute,
        int cbAttribute);

    /// <summary>获取 DWM 窗口属性。</summary>
    [DllImport(DllName)]
    internal static extern int DwmGetWindowAttribute(
        IntPtr hwnd,
        int dwAttribute,
        out RECT pvAttribute,
        int cbAttribute);

    [DllImport(DllName, EntryPoint = "DwmGetWindowAttribute")]
    internal static extern int GetCloaked(IntPtr hwnd, int attribute, out int value, int size);
}

internal static class Gdi32
{
    [DllImport("gdi32.dll")]
    internal static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool DeleteObject(IntPtr value);
}

#endregion
