using System.Drawing.Drawing2D;
using WindowTopMost.NativeMethods;

namespace WindowTopMost.Forms;

/// <summary>
/// 置顶窗口的蓝色边框覆盖层。
///
/// 设计要点：
/// - DwmGetWindowAttribute(DWMWA_EXTENDED_FRAME_BOUNDS) 获取窗口真实可见区域。
/// - SetWindowPos 直接定位（绕过 WinForms Bounds 开销，无 SWP_ASYNCWINDOWPOS 延迟）。
/// - Region 仅在尺寸变化时重建（位置变化不触发重建）。
/// - 每次定位同时调整 Z-order，确保边框始终在目标窗口之上。
/// - WS_EX_TRANSPARENT + WM_NCHITTEST→HTTRANSPARENT 保证鼠标穿透。
/// </summary>
internal sealed class BorderOverlayForm : Form
{
    /// <summary>
    /// 边框宽度（像素）。
    /// </summary>
    public const int BorderWidth = 4;

    /// <summary>
    /// 边框颜色（Windows 蓝）。
    /// </summary>
    private static readonly Color BorderColor = Color.FromArgb(0, 102, 204);

    private IntPtr _targetHwnd;
    private RECT _lastTargetRect;
    private int _zBoostCounter; // Z-order 提升计数器，避免过度调用

    private BorderOverlayForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        MinimizeBox = false;
        MaximizeBox = false;
        ControlBox = false;
        Text = "";

        SetStyle(ControlStyles.Selectable, false);
        SetStyle(ControlStyles.UserMouse, false);
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
    }

    /// <summary>
    /// 为目标窗口创建并显示蓝色边框。
    /// </summary>
    public static BorderOverlayForm Create(IntPtr targetHwnd)
    {
        if (!GetWindowVisibleRect(targetHwnd, out var rect))
            throw new InvalidOperationException("无法获取目标窗口位置");

        var form = new BorderOverlayForm
        {
            _targetHwnd = targetHwnd,
            _lastTargetRect = rect,
        };

        form.Location = new Point(rect.Left - BorderWidth, rect.Top - BorderWidth);
        form.Size = new Size(rect.Width + BorderWidth * 2, rect.Height + BorderWidth * 2);

        // Show 触发 OnLoad → RecreateRegion，此时已有正确尺寸和 Region
        form.Show();

        // 初始 Z-order 提升：确保覆盖层在目标之上
        User32.SetWindowPos(
            form.Handle,
            HWND.TOP,
            0, 0, 0, 0,
            SetWindowPosFlags.SWP_NOMOVE | SetWindowPosFlags.SWP_NOSIZE |
            SetWindowPosFlags.SWP_NOACTIVATE);

        return form;
    }

    /// <summary>
    /// 获取目标窗口的可见矩形。
    /// 优先使用 DwmGetAttribute(DWMWA_EXTENDED_FRAME_BOUNDS)，
    /// 回退到 GetWindowRect。
    /// </summary>
    private static bool GetWindowVisibleRect(IntPtr hwnd, out RECT rect)
    {
        if (DwmApi.DwmGetWindowAttribute(hwnd, DWM.DWMWA_EXTENDED_FRAME_BOUNDS, out rect,
                System.Runtime.InteropServices.Marshal.SizeOf<RECT>()) == 0)
        {
            return true;
        }

        return User32.GetWindowRect(hwnd, out rect);
    }

    /// <summary>
    /// 更新边框位置以跟随目标窗口。
    ///
    /// 优化策略：
    /// - 缓存矩形比较，无变化时仅每 5 次做一次 Z-order 提升。
    /// - 定位使用 SetWindowPos 同步（无 ASYNC 标志），保证实时性。
    /// - 仅当窗口尺寸变化时设置尺寸参数，避免触发不必要的 WM_SIZE。
    /// </summary>
    public void FollowTarget()
    {
        if (_targetHwnd == IntPtr.Zero)
            return;

        try
        {
            if (!User32.IsWindow(_targetHwnd) || !User32.IsWindowVisible(_targetHwnd))
            {
                Hide();
                return;
            }

            if (!GetWindowVisibleRect(_targetHwnd, out var rect))
                return;

            // ---- 位置/尺寸无变化：仅做周期性 Z-order 提升 ----
            if (rect.Left == _lastTargetRect.Left &&
                rect.Top == _lastTargetRect.Top &&
                rect.Width == _lastTargetRect.Width &&
                rect.Height == _lastTargetRect.Height)
            {
                // 每 5 次调用提升一次 Z-order（太频繁没必要）
                _zBoostCounter++;
                if (_zBoostCounter >= 5)
                {
                    _zBoostCounter = 0;
                    User32.SetWindowPos(
                        Handle, HWND.TOP,
                        0, 0, 0, 0,
                        SetWindowPosFlags.SWP_NOMOVE | SetWindowPosFlags.SWP_NOSIZE |
                        SetWindowPosFlags.SWP_NOACTIVATE);
                }
                return;
            }

            _lastTargetRect = rect;
            _zBoostCounter = 0;

            // ---- 位置/尺寸变化：同步定位 ----
            // 判断尺寸是否变化（决定是否需要传递尺寸参数）
            int newWidth = rect.Width + BorderWidth * 2;
            int newHeight = rect.Height + BorderWidth * 2;
            bool sizeChanged = (newWidth != Width || newHeight != Height);

            var flags = SetWindowPosFlags.SWP_NOACTIVATE;
            if (!sizeChanged)
                flags |= SetWindowPosFlags.SWP_NOSIZE;

            User32.SetWindowPos(
                Handle,
                HWND.TOP,
                rect.Left - BorderWidth,
                rect.Top - BorderWidth,
                newWidth,
                newHeight,
                flags);
        }
        catch
        {
            // 忽略更新错误
        }
    }

    /// <summary>
    /// 扩展样式：透明穿透 + 工具窗口 + 不激活。
    /// </summary>
    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= (int)(
                ExtendedWindowStyles.WS_EX_TRANSPARENT |
                ExtendedWindowStyles.WS_EX_TOOLWINDOW |
                ExtendedWindowStyles.WS_EX_NOACTIVATE);
            return cp;
        }
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        RecreateRegion();
    }

    /// <summary>
    /// 尺寸变化时重建 Region。
    /// （位置变化通过 SetWindowPos SWP_NOSIZE 跳过此路径）
    /// </summary>
    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        RecreateRegion();
    }

    private void RecreateRegion()
    {
        int w = Width;
        int h = Height;

        if (w <= BorderWidth * 2 || h <= BorderWidth * 2)
            return;

        using var path = new GraphicsPath(FillMode.Alternate);
        path.AddRectangle(new Rectangle(0, 0, w, h));
        path.AddRectangle(new Rectangle(
            BorderWidth, BorderWidth,
            w - BorderWidth * 2,
            h - BorderWidth * 2));

        // 释放旧 Region 避免 GDI 泄漏
        if (Region != null)
        {
            var oldRegion = Region;
            Region = null;
            oldRegion.Dispose();
        }

        Region = new Region(path);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BorderColor);
    }

    /// <summary>
    /// WM_NCHITTEST 返回 HTTRANSPARENT，确保鼠标穿透。
    /// </summary>
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM.WM_NCHITTEST)
        {
            m.Result = (IntPtr)HitTestResult.HTTRANSPARENT;
            return;
        }
        base.WndProc(ref m);
    }
}
