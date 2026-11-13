using WindowTopMost.Forms;

namespace WindowTopMost.Managers;

/// <summary>所有覆盖层均由应用 UI 线程创建、更新和销毁。</summary>
internal sealed class BorderOverlayManager
{
    private readonly Dictionary<IntPtr, BorderOverlayWindow> _overlays = new();
    private readonly HashSet<IntPtr> _reportedFailures = new();

    public bool AddBorder(IntPtr target)
    {
        if (target == IntPtr.Zero) return false;
        if (HasBorder(target)) return true;
        try
        {
            _overlays[target] = BorderOverlayWindow.Create(target);
            _reportedFailures.Remove(target);
            return true;
        }
        catch (Exception ex) { Report(target, ex); return false; }
    }

    public bool HasBorder(IntPtr target) => _overlays.TryGetValue(target, out var form) && !form.IsDisposed;

    public bool IsBorderVisible(IntPtr target) => _overlays.TryGetValue(target, out var form) && !form.IsDisposed && form.Visible;

    public void UpdatePosition(IntPtr target, bool livePosition = false)
    {
        if (!_overlays.TryGetValue(target, out var form)) return;
        if (form.IsDisposed) { _overlays.Remove(target); return; }
        try { form.FollowTarget(livePosition); _reportedFailures.Remove(target); }
        catch (Exception ex) { Report(target, ex); }
    }

    public void RemoveBorder(IntPtr target)
    {
        _reportedFailures.Remove(target);
        if (!_overlays.Remove(target, out var form)) return;
        try { form.Dispose(); }
        catch (Exception ex) { AppLog.Write("释放边框失败", ex); }
    }

    public void RemoveAll()
    {
        foreach (var target in _overlays.Keys.ToArray()) RemoveBorder(target);
        _reportedFailures.Clear();
    }

    private void Report(IntPtr target, Exception ex)
    {
        if (_reportedFailures.Add(target)) AppLog.Write("更新窗口边框失败", ex);
    }
}

