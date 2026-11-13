using System.Text;
using WindowTopMost.Forms;
using WindowTopMost.Managers;
using WindowTopMost.NativeMethods;

namespace WindowTopMost;

internal sealed class AppContext : ApplicationContext
{
    private const long UnconfirmedTimeoutMs = 5000;
    private static readonly HashSet<string> ExcludedShellClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman",
        "WorkerW",
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd",
        "NotifyIconOverflowWindow",
        "TopLevelWindowForOverflowXamlIsland",
        "TaskListThumbnailWnd",
    };

    private readonly HiddenWindow _hiddenWindow = new();
    private readonly ConfigManager _configManager = new();
    private readonly TopMostManager _topMostManager = new();
    private readonly BorderOverlayManager _borders = new();
    private readonly ToastManager _toast = new();
    private readonly StartupManager _startup = new();
    private readonly System.Windows.Forms.Timer _syncTimer = new() { Interval = 300 };
    private readonly System.Windows.Forms.Timer _motionTimer = new() { Interval = BorderMotionTracker.FrameInterval };
    private readonly BorderMotionTracker _motion = new();
    private readonly List<IntPtr> _hooks = new();
    private readonly HashSet<IntPtr> _updating = new();
    private readonly HashSet<IntPtr> _pendingOperations = new();
    private readonly CancellationTokenSource _lifetime = new();
    private readonly HotkeyManager _hotkeys;
    private readonly TrayManager _tray;
    private readonly WinEventDelegate _eventCallback;
    private Config _config;
    private bool _disposed;
    private bool _cancellingAll;
    private bool _editingHotkey;

    public AppContext()
    {
        _hotkeys = new HotkeyManager(_hiddenWindow.Handle);
        _tray = new TrayManager();
        _eventCallback = OnWindowEvent;
        _config = _configManager.Load();
        try
        {
            _hiddenWindow.HotkeyPressed += OnHotkey;
            _hiddenWindow.SessionEnding += OnSessionEnding;
            _tray.ModifyHotkeyClicked += OnModifyHotkey;
            _tray.ToggleAutoStartupClicked += OnToggleStartup;
            _tray.CancelAllClicked += (_, _) => CancelAll();
            _tray.ExitClicked += (_, _) => ExitThread();
            _syncTimer.Tick += (_, _) => SyncAll();
            _motionTimer.Tick += (_, _) => FollowMovingWindows();
            _config.AutoStartup = _startup.IsEnabled();
            _tray.SetAutoStartupChecked(_config.AutoStartup);
            _tray.Show();
            InstallHook(WinEvent.EVENT_OBJECT_DESTROY, WinEvent.EVENT_OBJECT_HIDE);
            InstallHook(WinEvent.EVENT_OBJECT_LOCATIONCHANGE, WinEvent.EVENT_OBJECT_LOCATIONCHANGE);
            InstallHook(WinEvent.EVENT_OBJECT_CLOAKED, WinEvent.EVENT_OBJECT_UNCLOAKED);
            InstallHook(WinEvent.EVENT_SYSTEM_MINIMIZESTART, WinEvent.EVENT_SYSTEM_MINIMIZEEND);
            InstallHook(WinEvent.EVENT_SYSTEM_FOREGROUND, WinEvent.EVENT_SYSTEM_FOREGROUND);
            InstallHook(WinEvent.EVENT_SYSTEM_MOVESIZESTART, WinEvent.EVENT_SYSTEM_MOVESIZEEND);
            if (!_hotkeys.TryChange(_config.Hotkey, _ => { }, out var error))
                Warn("快捷键注册失败", error!);
            else if (_configManager.LoadWarning != null)
                Warn("配置提示", _configManager.LoadWarning);
            Application.ApplicationExit += OnApplicationExit;
        }
        catch { Dispose(); throw; }
    }

    private void InstallHook(uint first, uint last)
    {
        var hook = User32.SetWinEventHook(first, last, IntPtr.Zero, _eventCallback, 0, 0,
            WinEvent.WINEVENT_OUTOFCONTEXT | WinEvent.WINEVENT_SKIPOWNPROCESS);
        if (hook == IntPtr.Zero) AppLog.Write($"窗口事件钩子安装失败：{first:X}，将使用定时同步。");
        else _hooks.Add(hook);
    }

    // OUTOFCONTEXT 回调由安装钩子的 UI 线程分发，不再 Post 到普通线程池上下文。
    private void OnWindowEvent(IntPtr hook, uint kind, IntPtr hwnd, int objectId, int childId, uint thread, uint time)
    {
        if (_disposed) return;
        try
        {
            if (kind == WinEvent.EVENT_SYSTEM_FOREGROUND) { SyncAll(); return; }
            if (!_topMostManager.IsPinned(hwnd)) return;
            if (kind >= WinEvent.EVENT_OBJECT_DESTROY && objectId != WinEvent.OBJID_WINDOW) return;
            if (kind != WinEvent.EVENT_OBJECT_LOCATIONCHANGE && kind >= WinEvent.EVENT_OBJECT_DESTROY &&
                childId != WinEvent.CHILDID_SELF) return;
            if (kind == WinEvent.EVENT_OBJECT_DESTROY)
            {
                // 即使正处于 SetWindowPos 的重入回调，也立即忘记已销毁的句柄。
                Forget(hwnd);
                return;
            }
            if (_pendingOperations.Contains(hwnd)) return;
            if (kind is WinEvent.EVENT_OBJECT_LOCATIONCHANGE or WinEvent.EVENT_SYSTEM_MOVESIZESTART)
            {
                if (!_borders.HasBorder(hwnd)) SyncWindow(hwnd);
                else _borders.UpdatePosition(hwnd, livePosition: true);
                if (_borders.IsBorderVisible(hwnd))
                {
                    _motion.Touch(hwnd);
                    _motionTimer.Start();
                }
                return;
            }
            if (kind == WinEvent.EVENT_SYSTEM_MOVESIZEEND)
            {
                _motion.Remove(hwnd);
                _motionTimer.Enabled = _motion.Count > 0;
                SyncWindow(hwnd); // 拖动结束后重新校准 DWM 可见边距。
                return;
            }
            if (kind is WinEvent.EVENT_OBJECT_HIDE or WinEvent.EVENT_OBJECT_SHOW or
                WinEvent.EVENT_OBJECT_CLOAKED or WinEvent.EVENT_OBJECT_UNCLOAKED or
                WinEvent.EVENT_SYSTEM_MINIMIZESTART or WinEvent.EVENT_SYSTEM_MINIMIZEEND)
            {
                _motion.Remove(hwnd);
                _motionTimer.Enabled = _motion.Count > 0;
                SyncWindow(hwnd);
            }
        }
        catch (Exception ex) { AppLog.Write("处理窗口事件失败", ex); }
    }

    private void SyncWindow(IntPtr hwnd)
    {
        if (_pendingOperations.Contains(hwnd) || !_updating.Add(hwnd)) return;
        try
        {
            if (!_topMostManager.IsSameWindow(hwnd)) { Forget(hwnd); return; }
            if (!_topMostManager.IsStillTopMost(hwnd))
            {
                if (_topMostManager.IsConfirmed(hwnd)) Forget(hwnd);
                return;
            }
            _topMostManager.Confirm(hwnd);
            if (!_borders.HasBorder(hwnd)) _borders.AddBorder(hwnd);
            _borders.UpdatePosition(hwnd, livePosition: _motion.Contains(hwnd));
        }
        finally { _updating.Remove(hwnd); }
    }

    private void SyncAll()
    {
        if (_disposed) return;
        foreach (var stale in _topMostManager.PruneStaleUnconfirmed(UnconfirmedTimeoutMs))
            Forget(stale);
        foreach (var hwnd in _topMostManager.Handles) SyncWindow(hwnd);
        UpdateTimer();
    }

    private void Forget(IntPtr hwnd)
    {
        _motion.Remove(hwnd);
        _motionTimer.Enabled = !_disposed && _motion.Count > 0;
        _topMostManager.Forget(hwnd);
        _borders.RemoveBorder(hwnd);
        UpdateTimer();
    }

    private void UpdateTimer() => _syncTimer.Enabled = !_disposed && _topMostManager.Count > 0;

    private void FollowMovingWindows()
    {
        if (_disposed) return;
        foreach (var hwnd in _motion.ActiveWindows())
        {
            if (_pendingOperations.Contains(hwnd)) continue;
            if (!_topMostManager.IsSameWindow(hwnd)) { Forget(hwnd); continue; }
            _borders.UpdatePosition(hwnd, livePosition: true);
        }
        _motionTimer.Enabled = _motion.Count > 0;
    }

    private async void OnHotkey(int id)
    {
        if (_disposed || _editingHotkey || !_hotkeys.IsActiveId(id)) return;
        var hwnd = User32.GetForegroundWindow();
        if (hwnd == IntPtr.Zero || !User32.IsWindowVisible(hwnd)) return;
        User32.GetWindowThreadProcessId(hwnd, out uint process);
        if (process == Environment.ProcessId) return;
        if (!_topMostManager.IsPinned(hwnd) && IsSystemShellWindow(hwnd))
        {
            Warn("无法置顶系统窗口", "不支持置顶桌面或任务栏。");
            return;
        }
        if (!_pendingOperations.Add(hwnd)) return;
        try
        {
            string title = _topMostManager.GetWindowTitle(hwnd);
            bool shouldUnpin = _topMostManager.IsPinned(hwnd) &&
                (_topMostManager.IsConfirmed(hwnd) || _topMostManager.IsStillTopMost(hwnd));
            if (shouldUnpin)
            {
                var result = await _topMostManager.UnpinAsync(hwnd, _lifetime.Token);
                if (_disposed) return;
                if (!result.Success) { Warn("取消置顶失败", result.Error!); return; }
                _borders.RemoveBorder(hwnd);
                _motion.Remove(hwnd);
                _toast.Show("已恢复原窗口状态", title, ToastType.Unpin);
            }
            else
            {
                var result = await _topMostManager.PinAsync(hwnd, _lifetime.Token);
                if (_disposed) return;
                if (!result.Success) { Warn("置顶失败", result.Error!); return; }
                if (!_borders.AddBorder(hwnd)) Warn("已置顶，但边框创建失败", "详情见日志，稍后将自动重试。");
                else _toast.Show("已置顶", title, ToastType.Pin);
            }
        }
        catch (Exception ex) { AppLog.Write("切换置顶失败", ex); if (!_disposed) Warn("操作失败", ex.Message); }
        finally { _pendingOperations.Remove(hwnd); if (!_disposed) UpdateTimer(); }
    }

    private static bool IsSystemShellWindow(IntPtr hwnd)
    {
        var className = new StringBuilder(128);
        int length = User32.GetClassNameW(hwnd, className, className.Capacity);
        return length > 0 && ExcludedShellClasses.Contains(className.ToString());
    }

    private void OnModifyHotkey(object? sender, EventArgs e)
    {
        if (_editingHotkey) return;
        _editingHotkey = true;
        string currentText = _hotkeys.Current?.ToString() ?? _config.Hotkey;
        _hotkeys.Suspend();
        try
        {
            using var form = new HotkeySettingForm(currentText, text =>
            {
                return _hotkeys.TryChange(text, canonical =>
                {
                    var updated = new Config { Hotkey = canonical, AutoStartup = _startup.IsEnabled() };
                    _configManager.Save(updated);
                    _config = updated;
                }, out var error) ? null : error;
            });
            form.ShowDialog();
        }
        finally
        {
            _editingHotkey = false;
            if (!_disposed && !_hotkeys.Resume(out var resumeError) && resumeError != null)
                Warn("快捷键恢复失败", resumeError);
        }
    }

    private void OnToggleStartup(object? sender, EventArgs e)
    {
        try
        {
            if (_startup.IsEnabled()) _startup.Disable();
            else _startup.Enable();
            _config.AutoStartup = _startup.IsEnabled();
            _configManager.Save(_config);
        }
        catch (Exception ex) { AppLog.Write("更新开机启动设置失败", ex); Warn("更新设置失败", ex.Message); }
        finally { _tray.SetAutoStartupChecked(_startup.IsEnabled()); }
    }

    private async void CancelAll()
    {
        if (_disposed || _cancellingAll) return;
        _cancellingAll = true;
        var targets = _topMostManager.Handles
            .Where(hwnd => !_pendingOperations.Contains(hwnd) && _pendingOperations.Add(hwnd))
            .ToArray();
        if (targets.Length == 0)
        {
            _cancellingAll = false;
            if (_topMostManager.Count == 0) _toast.Show("已恢复所有窗口的原状态", "", ToastType.Unpin);
            return;
        }
        try
        {
            var tasks = targets.Select(async hwnd =>
            {
                var result = await _topMostManager.UnpinAsync(hwnd, _lifetime.Token);
                if (_disposed) return;
                if (result.Success) { _borders.RemoveBorder(hwnd); _motion.Remove(hwnd); }
            }).ToArray();
            await Task.WhenAll(tasks);
            if (_disposed) return;
            if (_topMostManager.Count > 0) Warn("部分窗口恢复失败", "未成功的窗口仍保留记录，请重试。");
            else _toast.Show("已恢复所有窗口的原状态", "", ToastType.Unpin);
        }
        catch (Exception ex) { AppLog.Write("恢复窗口失败", ex); if (!_disposed) Warn("恢复失败", ex.Message); }
        finally
        {
            foreach (var hwnd in targets) _pendingOperations.Remove(hwnd);
            _cancellingAll = false;
            if (!_disposed) UpdateTimer();
        }
    }

    private void Warn(string title, string message) => _toast.Show(title, message, ToastType.Warning);
    private void OnApplicationExit(object? sender, EventArgs e) => Dispose();
    private void OnSessionEnding() => Dispose();

    protected override void ExitThreadCore()
    {
        Dispose();
        base.ExitThreadCore();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            _disposed = true;
            _lifetime.Cancel();
            Application.ApplicationExit -= OnApplicationExit;
            _hiddenWindow.SessionEnding -= OnSessionEnding;
            _syncTimer.Dispose();
            _motionTimer.Dispose();
            foreach (var hook in _hooks) User32.UnhookWinEvent(hook);
            _hooks.Clear();
            Cleanup("还原置顶窗口", () =>
            {
                int failed = _topMostManager.ClearAll();
                if (failed > 0) AppLog.Write($"退出时有 {failed} 个窗口未在退出前确认还原。");
            });
            Cleanup("边框", _borders.RemoveAll);
            Cleanup("快捷键", _hotkeys.Dispose);
            Cleanup("通知", _toast.Dispose);
            Cleanup("托盘", _tray.Dispose);
            Cleanup("消息窗口", _hiddenWindow.Dispose);
            _lifetime.Dispose();
        }
        base.Dispose(disposing);
    }

    private static void Cleanup(string name, Action action)
    {
        try { action(); }
        catch (Exception ex) { AppLog.Write($"清理{name}失败", ex); }
    }
}
