namespace WindowTopMost.Managers;

/// <summary>
/// Toast 通知类型。
/// </summary>
internal enum ToastType
{
    Pin,
    Unpin,
    Warning,
}

/// <summary>
/// Toast 通知管理器。
/// 在目标屏幕右下角显示提示消息，警告停留时间更长。
/// 同一时间只显示一个 Toast，新的会替换旧的。
/// </summary>
internal class ToastManager : IDisposable
{
    // 同一时间只保留一个 Toast 实例
    private Forms.ToastForm? _currentToast;

    /// <summary>
    /// 显示 Toast 通知。
    /// </summary>
    /// <param name="title">标题文字（如 "已置顶"、"已取消置顶"）</param>
    /// <param name="message">详细消息（如窗口标题）</param>
    /// <param name="type">通知类型，决定图标</param>
    public void Show(string title, string message, ToastType type)
    {
        try
        {
            // 关闭上一个 Toast
            if (_currentToast != null && !_currentToast.IsDisposed)
            {
                _currentToast.Close();
                _currentToast.Dispose();
            }

            var toast = new Forms.ToastForm(title, message, type);
            toast.FormClosed += (s, e) =>
            {
                if (_currentToast == toast)
                    _currentToast = null;
            };
            toast.Show();
            _currentToast = toast;
        }
        catch (Exception ex)
        {
            AppLog.Write("显示通知失败", ex);
        }
    }

    public void Dispose()
    {
        _currentToast?.Dispose();
        _currentToast = null;
    }
}
