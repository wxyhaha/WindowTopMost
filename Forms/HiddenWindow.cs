using WindowTopMost.NativeMethods;

namespace WindowTopMost.Forms;

/// <summary>
/// 隐藏消息窗口。
/// 作为 Win32 消息泵，接收全局快捷键 (WM_HOTKEY) 等消息。
/// 不显示任何 UI，仅在后台运行。
/// </summary>
internal sealed class HiddenWindow : NativeWindow, IDisposable
{
    private bool _disposed;

    /// <summary>
    /// 按下全局快捷键时触发。
    /// </summary>
    public event Action<int>? HotkeyPressed;

    /// <summary>
    /// Windows 会话结束（注销/关机）时触发。
    /// </summary>
    public event Action? SessionEnding;

    public HiddenWindow()
    {
        // 创建一个不可见的窗口用于接收消息
        CreateHandle(new CreateParams
        {
            Caption = "WindowTopMost_HiddenWindow",
            // 使用最简样式，不显示
            Style = 0,
            ExStyle = 0,
            Parent = IntPtr.Zero,
        });
    }

    /// <summary>
    /// 隐藏窗口的消息处理。
    /// </summary>
    protected override void WndProc(ref Message m)
    {
        switch (m.Msg)
        {
            case WM.WM_HOTKEY:
                // 全局快捷键触发
                HotkeyPressed?.Invoke(m.WParam.ToInt32());
                return;
            case WM.WM_ENDSESSION:
                if (m.WParam != IntPtr.Zero)
                    SessionEnding?.Invoke();
                return;
        }

        base.WndProc(ref m);
    }

    /// <summary>
    /// 获取此窗口的 HWND。
    /// </summary>
    public new IntPtr Handle => base.Handle;

    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            DestroyHandle();
        }
    }
}
