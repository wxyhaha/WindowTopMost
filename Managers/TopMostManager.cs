using WindowTopMost.NativeMethods;

namespace WindowTopMost.Managers;

/// <summary>
/// 已置顶窗口的信息。
/// </summary>
internal class PinnedWindowInfo
{
    public IntPtr Hwnd { get; init; }
    public string? Title { get; set; }
}

/// <summary>
/// 置顶管理器。
/// 维护所有已置顶窗口的 HashSet，负责置顶/取消置顶操作。
/// 不直接操作 UI，由外部协调 BorderOverlay 和 Toast。
/// </summary>
internal class TopMostManager
{
    /// <summary>
    /// 已置顶窗口字典。Key = HWND。
    /// </summary>
    private readonly Dictionary<IntPtr, PinnedWindowInfo> _pinnedWindows = new();

    /// <summary>
    /// 获取所有已置顶窗口的快照。
    /// </summary>
    public IReadOnlyDictionary<IntPtr, PinnedWindowInfo> GetAllPinnedWindows()
    {
        // 返回快照，防止迭代时被修改
        lock (_pinnedWindows)
        {
            return new Dictionary<IntPtr, PinnedWindowInfo>(_pinnedWindows);
        }
    }

    /// <summary>
    /// 判断指定窗口是否已置顶。
    /// </summary>
    public bool IsPinned(IntPtr hwnd)
    {
        lock (_pinnedWindows)
        {
            return _pinnedWindows.ContainsKey(hwnd);
        }
    }

    /// <summary>
    /// 将窗口设置为置顶状态。
    /// 通过 Win32 SetWindowPos 的 HWND_TOPMOST 实现，不修改其他窗口 Z-Order。
    /// </summary>
    public void SetTopMost(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
            return;

        // 设置窗口为 TopMost
        User32.SetWindowPos(
            hwnd,
            HWND.TOPMOST,
            0, 0, 0, 0,
            SetWindowPosFlags.SWP_NOMOVE | SetWindowPosFlags.SWP_NOSIZE |
            SetWindowPosFlags.SWP_NOACTIVATE | SetWindowPosFlags.SWP_ASYNCWINDOWPOS);

        // 记录
        lock (_pinnedWindows)
        {
            if (!_pinnedWindows.ContainsKey(hwnd))
            {
                _pinnedWindows[hwnd] = new PinnedWindowInfo
                {
                    Hwnd = hwnd,
                    Title = GetWindowTitleSafe(hwnd),
                };
            }
        }
    }

    /// <summary>
    /// 取消窗口置顶状态。
    /// </summary>
    public void RemoveTopMost(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
            return;

        // 设为非 TopMost（仅在确实置顶过的前提下调用，避免影响其他窗口）
        User32.SetWindowPos(
            hwnd,
            HWND.NOTOPMOST,
            0, 0, 0, 0,
            SetWindowPosFlags.SWP_NOMOVE | SetWindowPosFlags.SWP_NOSIZE |
            SetWindowPosFlags.SWP_NOACTIVATE | SetWindowPosFlags.SWP_ASYNCWINDOWPOS);

        // 移除记录
        lock (_pinnedWindows)
        {
            _pinnedWindows.Remove(hwnd);
        }
    }

    /// <summary>
    /// 取消所有窗口的置顶状态。
    /// </summary>
    public void ClearAll()
    {
        List<IntPtr> hwnds;
        lock (_pinnedWindows)
        {
            hwnds = new List<IntPtr>(_pinnedWindows.Keys);
            _pinnedWindows.Clear();
        }

        foreach (var hwnd in hwnds)
        {
            try
            {
                if (User32.IsWindow(hwnd))
                {
                    User32.SetWindowPos(
                        hwnd,
                        HWND.NOTOPMOST,
                        0, 0, 0, 0,
                        SetWindowPosFlags.SWP_NOMOVE | SetWindowPosFlags.SWP_NOSIZE |
                        SetWindowPosFlags.SWP_NOACTIVATE | SetWindowPosFlags.SWP_ASYNCWINDOWPOS);
                }
            }
            catch
            {
                // 忽略单个窗口的清理错误
            }
        }
    }

    /// <summary>
    /// 获取已置顶窗口的标题。
    /// </summary>
    public string? GetWindowTitle(IntPtr hwnd)
    {
        lock (_pinnedWindows)
        {
            if (_pinnedWindows.TryGetValue(hwnd, out var info))
                return info.Title;
        }
        return GetWindowTitleSafe(hwnd);
    }

    /// <summary>
    /// 更新已置顶窗口的标题（窗口可能重命名）。
    /// </summary>
    public void UpdateWindowTitle(IntPtr hwnd)
    {
        lock (_pinnedWindows)
        {
            if (_pinnedWindows.TryGetValue(hwnd, out var info))
            {
                info.Title = GetWindowTitleSafe(hwnd);
            }
        }
    }

    /// <summary>
    /// 安全地获取窗口标题。
    /// </summary>
    private static string? GetWindowTitleSafe(IntPtr hwnd)
    {
        try
        {
            int len = User32.GetWindowTextLengthW(hwnd);
            if (len > 0)
            {
                var sb = new System.Text.StringBuilder(len + 1);
                User32.GetWindowTextW(hwnd, sb, sb.Capacity);
                return sb.ToString();
            }
        }
        catch { }
        return null;
    }
}
