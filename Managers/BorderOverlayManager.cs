using WindowTopMost.Forms;

namespace WindowTopMost.Managers;

/// <summary>
/// 蓝色边框覆盖层管理器。
/// 维护 HWND → BorderOverlayForm 的映射，负责创建、更新、销毁边框。
/// </summary>
internal class BorderOverlayManager
{
    /// <summary>
    /// 目标窗口 → 边框窗口 的映射。需线程安全访问。
    /// </summary>
    private readonly Dictionary<IntPtr, BorderOverlayForm> _overlays = new();

    /// <summary>
    /// 为目标窗口创建并显示蓝色边框。
    /// </summary>
    public void AddBorder(IntPtr targetHwnd)
    {
        if (targetHwnd == IntPtr.Zero)
            return;

        // 已存在则跳过
        if (HasBorder(targetHwnd))
            return;

        try
        {
            var overlay = BorderOverlayForm.Create(targetHwnd);
            lock (_overlays)
            {
                _overlays[targetHwnd] = overlay;
            }
        }
        catch
        {
            // 创建失败静默处理
        }
    }

    /// <summary>
    /// 移除目标窗口的蓝色边框。
    /// </summary>
    public void RemoveBorder(IntPtr targetHwnd)
    {
        BorderOverlayForm? overlay;
        lock (_overlays)
        {
            if (!_overlays.TryGetValue(targetHwnd, out overlay))
                return;
            _overlays.Remove(targetHwnd);
        }

        try
        {
            overlay?.Close();
            overlay?.Dispose();
        }
        catch
        {
            // 关闭失败静默处理
        }
    }

    /// <summary>
    /// 更新目标窗口的边框位置（窗口移动/缩放时调用）。
    /// </summary>
    public void UpdatePosition(IntPtr targetHwnd)
    {
        BorderOverlayForm? overlay;
        lock (_overlays)
        {
            if (!_overlays.TryGetValue(targetHwnd, out overlay))
                return;
        }

        try
        {
            if (overlay != null && !overlay.IsDisposed)
            {
                overlay.FollowTarget();
            }
            else
            {
                // 覆盖层已销毁，清理记录
                lock (_overlays)
                {
                    _overlays.Remove(targetHwnd);
                }
            }
        }
        catch
        {
            // 更新失败静默处理
        }
    }

    /// <summary>
    /// 销毁所有边框覆盖层。
    /// </summary>
    public void RemoveAll()
    {
        List<BorderOverlayForm> overlays;
        lock (_overlays)
        {
            overlays = new List<BorderOverlayForm>(_overlays.Values);
            _overlays.Clear();
        }

        foreach (var overlay in overlays)
        {
            try
            {
                overlay.Close();
                overlay.Dispose();
            }
            catch { }
        }
    }

    /// <summary>
    /// 检查目标窗口是否已有边框。
    /// </summary>
    public bool HasBorder(IntPtr targetHwnd)
    {
        lock (_overlays)
        {
            return _overlays.ContainsKey(targetHwnd);
        }
    }
}
