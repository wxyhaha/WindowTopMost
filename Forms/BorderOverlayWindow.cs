using System.ComponentModel;
using System.Runtime.InteropServices;
using WindowTopMost.NativeMethods;

namespace WindowTopMost.Forms;

/// <summary>原生透明窗口 + Direct2D，紧邻目标后方，交由 DWM 合成。</summary>
internal sealed class BorderOverlayWindow : NativeWindow, IDisposable
{
    public const int BorderWidth = 4;
    private readonly IntPtr _target;
    private Direct2DBorderRenderer? _renderer;
    private bool _following;
    public bool IsDisposed { get; private set; }
    public bool Visible { get; private set; }
    public Rectangle Bounds { get; private set; }
    public Size Size => Bounds.Size;
    public int Left => Bounds.Left;
    public int Top => Bounds.Top;
    public int RenderCount => _renderer?.RenderCount ?? 0;

    private BorderOverlayWindow(IntPtr target) => _target = target;

    public static BorderOverlayWindow Create(IntPtr target)
    {
        var window = new BorderOverlayWindow(target);
        try
        {
            window.CreateHandle(new CreateParams
            {
                Caption = "WindowTopMost_Direct2DBorder",
                Style = unchecked((int)(WindowStyles.WS_POPUP | WindowStyles.WS_DISABLED)),
                ExStyle = (int)(ExtendedWindowStyles.WS_EX_LAYERED | ExtendedWindowStyles.WS_EX_TRANSPARENT |
                    ExtendedWindowStyles.WS_EX_TOOLWINDOW | ExtendedWindowStyles.WS_EX_NOACTIVATE | ExtendedWindowStyles.WS_EX_TOPMOST),
                Width = 1, Height = 1,
            });
            window.InitializeComposition();
            window._renderer = new Direct2DBorderRenderer(window.Handle);
            window.FollowTarget();
            return window;
        }
        catch { window.Dispose(); throw; }
    }

    private void InitializeComposition()
    {
        // 空的屏外 blur region 使 HWND render target 的 alpha 参与桌面合成。
        IntPtr region = Gdi32.CreateRectRgn(-32768, 0, -32767, 1);
        if (region == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
        try
        {
            var blur = new DWM_BLURBEHIND { Flags = 3, Enable = true, Region = region };
            Marshal.ThrowExceptionForHR(DwmApi.DwmEnableBlurBehindWindow(Handle, in blur));
        }
        finally { Gdi32.DeleteObject(region); }
        if (!User32.SetLayeredWindowAttributes(Handle, 0, 255, 3)) // LWA_COLORKEY | LWA_ALPHA
            throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    public void FollowTarget(bool livePosition = false)
    {
        if (IsDisposed || _following) return;
        _following = true;
        try
        {
            bool cloaked = (!livePosition || !Visible) &&
                DwmApi.GetCloaked(_target, 14, out int value, sizeof(int)) == 0 && value != 0;
            if (!User32.IsWindow(_target) || !User32.IsWindowVisible(_target) || User32.IsIconic(_target) || cloaked)
            {
                if (Visible) User32.ShowWindow(Handle, 0);
                Visible = false;
                return;
            }
            // 与目标的可见合成矩形对齐，不用预测坐标替代 DWM 的当前帧。
            if (DwmApi.DwmGetWindowAttribute(_target, DWM.DWMWA_EXTENDED_FRAME_BOUNDS, out var rect, Marshal.SizeOf<RECT>()) != 0 &&
                !User32.GetWindowRect(_target, out rect))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            if (rect.Width <= 0 || rect.Height <= 0) return;

            bool inset = User32.IsZoomed(_target);
            var targetRect = new Rectangle(rect.Left, rect.Top, rect.Width, rect.Height);
            var screenBounds = Screen.FromRectangle(targetRect).Bounds;
            Rectangle next;
            if (inset)
            {
                // 最大化窗口贴近屏幕边缘，改用目标前方的内嵌边框以免边框隐没在屏外或溢出到邻屏。
                next = Rectangle.Intersect(targetRect, screenBounds);
                if (next.Width <= BorderWidth * 2 || next.Height <= BorderWidth * 2)
                    next = targetRect;
            }
            else
            {
                next = new Rectangle(rect.Left - BorderWidth, rect.Top - BorderWidth,
                    rect.Width + BorderWidth * 2, rect.Height + BorderWidth * 2);
                if (screenBounds.Contains(targetRect))
                    next = Rectangle.Intersect(next, screenBounds);
            }

            bool moved = Bounds.Location != next.Location;
            bool resized = Bounds.Size != next.Size;
            IntPtr insertAfter;
            bool reorder;
            if (inset)
            {
                IntPtr prev = User32.GetWindow(_target, 3); // GW_HWNDPREV
                reorder = prev != Handle;
                insertAfter = prev == IntPtr.Zero ? HWND.TOPMOST : prev;
            }
            else
            {
                reorder = User32.GetWindow(Handle, 3) != _target; // GW_HWNDPREV
                insertAfter = _target;
            }

            if (moved || resized || reorder || !Visible)
            {
                var flags = SetWindowPosFlags.SWP_NOACTIVATE | SetWindowPosFlags.SWP_NOOWNERZORDER |
                    SetWindowPosFlags.SWP_NOREDRAW;
                if (!moved) flags |= SetWindowPosFlags.SWP_NOMOVE;
                if (!resized) flags |= SetWindowPosFlags.SWP_NOSIZE;
                if (!reorder) flags |= SetWindowPosFlags.SWP_NOZORDER;
                if (!User32.SetWindowPos(Handle, insertAfter, next.X, next.Y, next.Width, next.Height, flags))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                Bounds = next;
            }
            _renderer!.Draw(next.Size); // 仅尺寸改变或设备丢失时绘制。
            if (!Visible)
            {
                User32.ShowWindow(Handle, 8); // SW_SHOWNA
                Visible = true;
                // ShowWindow 可能调整层级，再次约束相对 Z-Order。
                IntPtr after = inset ? GetInsetInsertAfter() : _target;
                if (after != Handle)
                {
                    User32.SetWindowPos(Handle, after, 0, 0, 0, 0,
                        SetWindowPosFlags.SWP_NOMOVE | SetWindowPosFlags.SWP_NOSIZE |
                        SetWindowPosFlags.SWP_NOACTIVATE | SetWindowPosFlags.SWP_NOOWNERZORDER);
                }
            }
        }
        finally { _following = false; }
    }

    private IntPtr GetInsetInsertAfter()
    {
        IntPtr prev = User32.GetWindow(_target, 3);
        return prev == IntPtr.Zero ? HWND.TOPMOST : prev;
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == 0x14) { message.Result = (IntPtr)1; return; } // WM_ERASEBKGND
        base.WndProc(ref message);
        if (message.Msg == 0x0F && !_following && !IsDisposed && Visible) // WM_PAINT
        {
            try { _renderer?.Draw(Bounds.Size, force: true); }
            catch (Exception ex) { AppLog.Write("Direct2D 边框重绘失败", ex); }
        }
    }

    public void Dispose()
    {
        if (IsDisposed) return;
        IsDisposed = true;
        Visible = false;
        _renderer?.Dispose();
        _renderer = null;
        if (Handle != IntPtr.Zero) DestroyHandle();
    }
}
