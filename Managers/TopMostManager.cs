using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using WindowTopMost.NativeMethods;

namespace WindowTopMost.Managers;

internal readonly record struct WindowIdentity(uint ProcessId, uint ThreadId);
internal sealed record PinnedWindowInfo(WindowIdentity Identity, bool OriginallyTopMost, bool Confirmed = false, long CreatedTick = 0);
internal readonly record struct WindowOperation(bool Success, string? Error)
{
    public static WindowOperation Ok => new(true, null);
    public static WindowOperation Failed(string message) { AppLog.Write(message); return new(false, message); }
}

internal interface IWindowApi
{
    WindowIdentity? GetIdentity(IntPtr hwnd);
    bool IsTopMost(IntPtr hwnd);
    bool SetTopMost(IntPtr hwnd, bool value, out int error);
    string GetTitle(IntPtr hwnd);
}

internal sealed class Win32WindowApi : IWindowApi
{
    public WindowIdentity? GetIdentity(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !User32.IsWindow(hwnd)) return null;
        uint thread = User32.GetWindowThreadProcessId(hwnd, out uint process);
        return thread == 0 ? null : new WindowIdentity(process, thread);
    }
    public bool IsTopMost(IntPtr hwnd) =>
        (User32.GetWindowLongPtrW(hwnd, User32.GWL_EXSTYLE).ToInt64() & (long)ExtendedWindowStyles.WS_EX_TOPMOST) != 0;
    public bool SetTopMost(IntPtr hwnd, bool value, out int error)
    {
        bool result = User32.SetWindowPos(hwnd, value ? HWND.TOPMOST : HWND.NOTOPMOST, 0, 0, 0, 0,
            SetWindowPosFlags.SWP_NOMOVE | SetWindowPosFlags.SWP_NOSIZE | SetWindowPosFlags.SWP_NOACTIVATE |
            SetWindowPosFlags.SWP_ASYNCWINDOWPOS);
        error = result ? 0 : Marshal.GetLastWin32Error();
        return result;
    }
    public string GetTitle(IntPtr hwnd)
    {
        var text = new StringBuilder(512);
        User32.GetWindowTextW(hwnd, text, text.Capacity);
        return text.ToString();
    }
}

/// <summary>由 UI 线程独占；销毁时仅忘记句柄，不向已销毁窗口发送操作。</summary>
internal sealed class TopMostManager
{
    private readonly Dictionary<IntPtr, PinnedWindowInfo> _windows = new();
    private readonly IWindowApi _api;
    private readonly Func<long> _clock;
    public TopMostManager(IWindowApi? api = null, Func<long>? clock = null)
    {
        _api = api ?? new Win32WindowApi();
        _clock = clock ?? (() => Environment.TickCount64);
    }
    public int Count => _windows.Count;
    public IntPtr[] Handles => _windows.Keys.ToArray();
    public bool IsPinned(IntPtr hwnd) => _windows.ContainsKey(hwnd);
    public bool IsSameWindow(IntPtr hwnd) => _windows.TryGetValue(hwnd, out var info) && _api.GetIdentity(hwnd) == info.Identity;
    public bool IsStillTopMost(IntPtr hwnd) => IsSameWindow(hwnd) && _api.IsTopMost(hwnd);
    public bool IsConfirmed(IntPtr hwnd) => _windows.TryGetValue(hwnd, out var info) && info.Confirmed;
    public void Confirm(IntPtr hwnd)
    {
        if (_windows.TryGetValue(hwnd, out var info)) _windows[hwnd] = info with { Confirmed = true };
    }
    public string GetWindowTitle(IntPtr hwnd) => _api.GetTitle(hwnd);
    public void Forget(IntPtr hwnd) => _windows.Remove(hwnd);

    public IntPtr[] PruneStaleUnconfirmed(long maxAgeMs)
    {
        long now = _clock();
        var removed = new List<IntPtr>();
        foreach (var (hwnd, info) in _windows.ToArray())
        {
            if (info.Confirmed) continue;
            if (_api.GetIdentity(hwnd) != info.Identity || (!_api.IsTopMost(hwnd) && now - info.CreatedTick >= maxAgeMs))
            {
                _windows.Remove(hwnd);
                removed.Add(hwnd);
            }
        }
        return removed.ToArray();
    }

    public async Task<WindowOperation> PinAsync(IntPtr hwnd, CancellationToken cancellation = default)
    {
        var identity = _api.GetIdentity(hwnd);
        if (identity == null) return WindowOperation.Failed("目标窗口已关闭。");
        bool hasSame = _windows.TryGetValue(hwnd, out var existing) && existing.Identity == identity.Value;
        if (hasSame && (existing!.Confirmed || _api.IsTopMost(hwnd)))
        {
            Confirm(hwnd);
            return WindowOperation.Ok;
        }
        if (!hasSame) _windows.Remove(hwnd);
        bool original = hasSame ? existing!.OriginallyTopMost : _api.IsTopMost(hwnd);
        // 请求被接受后即保留清理记录，退出或取消时仍能恢复原状态。
        var result = Request(hwnd, identity.Value, true);
        if (!result.Success)
        {
            if (hasSame) Forget(hwnd);
            return result;
        }
        _windows[hwnd] = new(identity.Value, original, false, _clock());
        result = await VerifyAsync(hwnd, identity.Value, true, cancellation);
        if (result.Success) Confirm(hwnd);
        else if (_api.GetIdentity(hwnd) != identity) Forget(hwnd);
        // 超时不丢弃已排队请求：目标恢复响应后可能才执行，仍需跟踪并允许撤销。
        return result;
    }

    public async Task<WindowOperation> UnpinAsync(IntPtr hwnd, CancellationToken cancellation = default)
    {
        if (!_windows.TryGetValue(hwnd, out var info)) return WindowOperation.Ok;
        if (!IsSameWindow(hwnd)) { Forget(hwnd); return WindowOperation.Ok; }
        var result = Request(hwnd, info.Identity, info.OriginallyTopMost);
        if (!result.Success) return result;
        result = await VerifyAsync(hwnd, info.Identity, info.OriginallyTopMost, cancellation);
        if (result.Success) Forget(hwnd);
        return result;
    }

    private WindowOperation Request(IntPtr hwnd, WindowIdentity identity, bool value)
    {
        if (_api.GetIdentity(hwnd) != identity) return WindowOperation.Failed("目标窗口已关闭或已更换。");
        return _api.SetTopMost(hwnd, value, out int code) ? WindowOperation.Ok :
            WindowOperation.Failed($"无法修改窗口置顶状态：{new Win32Exception(code).Message}（{code}）");
    }

    private async Task<WindowOperation> VerifyAsync(IntPtr hwnd, WindowIdentity identity, bool value, CancellationToken cancellation)
    {
        for (int attempt = 0; attempt < 10; attempt++)
        {
            if (cancellation.IsCancellationRequested) return new(false, "操作已取消。");
            if (_api.GetIdentity(hwnd) != identity) return WindowOperation.Failed("目标窗口已关闭或已更换。");
            if (_api.IsTopMost(hwnd) == value) return WindowOperation.Ok;
            // 保持 UI 消息循环运行，允许窗口完成样式更新。
            try { await Task.Delay(30, cancellation); }
            catch (OperationCanceledException) { return new(false, "操作已取消。"); }
        }
        return WindowOperation.Failed("尚未确认窗口状态，已保留记录；可稍后重试或取消所有置顶。");
    }

    // 消息循环结束时不再等待异步回调，尽力恢复每个有效窗口并短暂确认异步还原结果。
    public int ClearAll()
    {
        var pending = new List<(IntPtr Hwnd, PinnedWindowInfo Info)>();
        int failed = 0;
        foreach (var hwnd in Handles)
        {
            if (!_windows.TryGetValue(hwnd, out var info)) continue;
            if (!IsSameWindow(hwnd)) { Forget(hwnd); continue; }
            var result = Request(hwnd, info.Identity, info.OriginallyTopMost);
            if (!result.Success) { failed++; continue; }
            if (_api.IsTopMost(hwnd) == info.OriginallyTopMost) Forget(hwnd);
            else pending.Add((hwnd, info));
        }
        if (pending.Count > 0)
        {
            for (int i = 0; i < 6 && pending.Count > 0; i++)
            {
                Thread.Sleep(10);
                for (int j = pending.Count - 1; j >= 0; j--)
                {
                    var (hwnd, info) = pending[j];
                    if (!IsSameWindow(hwnd) || _api.IsTopMost(hwnd) == info.OriginallyTopMost)
                    {
                        Forget(hwnd);
                        pending.RemoveAt(j);
                    }
                }
            }
            failed += pending.Count;
        }
        return failed;
    }
}
