using System.Threading;
using WindowTopMost.Forms;
using WindowTopMost.Managers;
using WindowTopMost.NativeMethods;

namespace WindowTopMost;

/// <summary>
/// 主应用程序上下文。
/// 组合所有 Manager，协调各模块的交互。
/// </summary>
internal sealed class AppContext : ApplicationContext
{
    // ---- 核心组件 ----
    private readonly HiddenWindow _hiddenWindow;
    private readonly ConfigManager _configManager;
    private readonly HotkeyManager _hotkeyManager;
    private readonly TopMostManager _topMostManager;
    private readonly BorderOverlayManager _borderOverlayManager;
    private readonly TrayManager _trayManager;
    private readonly StartupManager _startupManager;
    private readonly ToastManager _toastManager;

    // ---- UI 线程同步上下文 ----
    private readonly SynchronizationContext _uiContext;

    // ---- WinEvent 钩子 ----
    private readonly List<IntPtr> _eventHooks = new();
    // 分别保存各事件委托，防止 GC 回收
    private WinEventDelegate? _locationDelegate;
    private WinEventDelegate? _destroyDelegate;
    private WinEventDelegate? _hideDelegate;
    private WinEventDelegate? _moveSizeStartDelegate;
    private WinEventDelegate? _moveSizeEndDelegate;

    // ---- 位置同步定时器（兜底机制，300ms） ----
    private readonly System.Windows.Forms.Timer _positionSyncTimer;

    // ---- 配置快照 ----
    private Config _config;

    // ---- 退出标志 ----
    private volatile bool _isExiting;

    // ---- 拖拽标志（保留供拖拽期间优化使用） ----
#pragma warning disable CS0414
    private volatile bool _isDragging;
#pragma warning restore CS0414

    public AppContext()
    {
        // 捕获 UI 线程的同步上下文
        _uiContext = SynchronizationContext.Current ?? new SynchronizationContext();

        // 1. 读取配置
        _configManager = new ConfigManager();
        _config = _configManager.Load();

        // 2. 创建隐藏窗口作为消息泵
        _hiddenWindow = new HiddenWindow();

        // 3. 初始化各管理器
        _topMostManager = new TopMostManager();
        _borderOverlayManager = new BorderOverlayManager();
        _hotkeyManager = new HotkeyManager(_hiddenWindow.Handle);
        _toastManager = new ToastManager();
        _trayManager = new TrayManager();
        _startupManager = new StartupManager();

        // 4. 连接事件
        WireEvents();

        // 5. 注册全局快捷键
        RegisterHotkeyFromConfig();

        // 6. 安装 WinEventHook（实时跟踪窗口移动/关闭）
        InstallWinEventHooks();

        // 7. 创建位置同步定时器（兜底）
        _positionSyncTimer = new System.Windows.Forms.Timer
        {
            Interval = 100, // 100ms 检查一次（轻量级兜底）
        };
        _positionSyncTimer.Tick += OnPositionSyncTick;
        _positionSyncTimer.Start();

        // 8. 同步开机启动状态到托盘菜单
        _trayManager.SetAutoStartupChecked(_config.AutoStartup);

        // 9. 显示托盘图标
        _trayManager.Show();

        // 10. 程序退出时清理
        Application.ApplicationExit += OnApplicationExit;
    }

    /// <summary>
    /// 连接各组件之间的事件。
    /// </summary>
    private void WireEvents()
    {
        _hiddenWindow.HotkeyPressed += OnHotkeyPressed;

        _trayManager.ModifyHotkeyClicked += OnModifyHotkeyClicked;
        _trayManager.ToggleAutoStartupClicked += OnToggleAutoStartupClicked;
        _trayManager.CancelAllClicked += OnCancelAllClicked;
        _trayManager.ExitClicked += OnExitClicked;

        _hotkeyManager.RegisterFailed += (msg) =>
        {
            _toastManager.Show("快捷键注册失败", msg, ToastType.Warning);
        };
    }

    // ================================================================
    // WinEventHook 实现
    // ================================================================

    /// <summary>
    /// 安装三个独立的 WinEventHook，分别跟踪窗口移动、销毁和隐藏。
    /// 使用 WINEVENT_OUTOFCONTEXT 标志，回调在 UI 线程消息泵中执行。
    /// 每个钩子使用独立的委托实例防止 GC 回收。
    /// </summary>
    private void InstallWinEventHooks()
    {
        // 钩子 1：窗口位置变化（移动/缩放/最大化/还原）
        _locationDelegate = OnWindowLocationChanged;
        var hook1 = User32.SetWinEventHook(
            WinEvent.EVENT_OBJECT_LOCATIONCHANGE,
            WinEvent.EVENT_OBJECT_LOCATIONCHANGE,
            IntPtr.Zero, _locationDelegate,
            0, 0,
            WinEvent.WINEVENT_OUTOFCONTEXT | WinEvent.WINEVENT_SKIPOWNPROCESS);
        _eventHooks.Add(hook1);

        // 钩子 2：窗口销毁
        _destroyDelegate = OnWindowDestroyed;
        var hook2 = User32.SetWinEventHook(
            WinEvent.EVENT_OBJECT_DESTROY,
            WinEvent.EVENT_OBJECT_DESTROY,
            IntPtr.Zero, _destroyDelegate,
            0, 0,
            WinEvent.WINEVENT_OUTOFCONTEXT | WinEvent.WINEVENT_SKIPOWNPROCESS);
        _eventHooks.Add(hook2);

        // 钩子 3：窗口隐藏（最小化或关闭时可能先隐藏）
        _hideDelegate = OnWindowHidden;
        var hook3 = User32.SetWinEventHook(
            WinEvent.EVENT_OBJECT_HIDE,
            WinEvent.EVENT_OBJECT_HIDE,
            IntPtr.Zero, _hideDelegate,
            0, 0,
            WinEvent.WINEVENT_OUTOFCONTEXT | WinEvent.WINEVENT_SKIPOWNPROCESS);
        _eventHooks.Add(hook3);

        // 钩子 4：拖拽开始（优化：可在此期间提高同步频率）
        _moveSizeStartDelegate = OnMoveSizeStart;
        var hook4 = User32.SetWinEventHook(
            WinEvent.EVENT_SYSTEM_MOVESIZESTART,
            WinEvent.EVENT_SYSTEM_MOVESIZESTART,
            IntPtr.Zero, _moveSizeStartDelegate,
            0, 0,
            WinEvent.WINEVENT_OUTOFCONTEXT | WinEvent.WINEVENT_SKIPOWNPROCESS);
        _eventHooks.Add(hook4);

        // 钩子 5：拖拽结束（执行最终位置同步）
        _moveSizeEndDelegate = OnMoveSizeEnd;
        var hook5 = User32.SetWinEventHook(
            WinEvent.EVENT_SYSTEM_MOVESIZEEND,
            WinEvent.EVENT_SYSTEM_MOVESIZEEND,
            IntPtr.Zero, _moveSizeEndDelegate,
            0, 0,
            WinEvent.WINEVENT_OUTOFCONTEXT | WinEvent.WINEVENT_SKIPOWNPROCESS);
        _eventHooks.Add(hook5);
    }

    /// <summary>
    /// 窗口位置变化回调。
    /// 条件放宽：只检查 idObject == OBJID_WINDOW，不检查 idChild，
    /// 因为某些窗口移动时 idChild 可能不是 CHILDID_SELF。
    /// </summary>
    private void OnWindowLocationChanged(
        IntPtr hWinEventHook, uint eventType, IntPtr hwnd,
        int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
    {
        // 只关心顶级窗口级别的事件
        if (idObject != WinEvent.OBJID_WINDOW)
            return;
        if (hwnd == IntPtr.Zero || !_topMostManager.IsPinned(hwnd))
            return;

        // 更新边框位置（在 UI 线程上同步执行）
        _borderOverlayManager.UpdatePosition(hwnd);
    }

    /// <summary>
    /// 窗口销毁回调。
    /// </summary>
    private void OnWindowDestroyed(
        IntPtr hWinEventHook, uint eventType, IntPtr hwnd,
        int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
    {
        if (idObject != WinEvent.OBJID_WINDOW || idChild != WinEvent.CHILDID_SELF)
            return;
        if (hwnd == IntPtr.Zero || !_topMostManager.IsPinned(hwnd))
            return;

        _uiContext.Post(_ =>
        {
            if (_isExiting) return;
            var title = _topMostManager.GetWindowTitle(hwnd);
            _topMostManager.RemoveTopMost(hwnd);
            _borderOverlayManager.RemoveBorder(hwnd);
            if (title != null)
                _toastManager.Show("已取消置顶", title, ToastType.Unpin);
        }, null);
    }

    /// <summary>
    /// 窗口隐藏回调。
    /// </summary>
    private void OnWindowHidden(
        IntPtr hWinEventHook, uint eventType, IntPtr hwnd,
        int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
    {
        if (idObject != WinEvent.OBJID_WINDOW || idChild != WinEvent.CHILDID_SELF)
            return;
        if (hwnd == IntPtr.Zero || !_topMostManager.IsPinned(hwnd))
            return;

        _uiContext.Post(_ =>
        {
            if (_isExiting) return;
            var title = _topMostManager.GetWindowTitle(hwnd);
            _topMostManager.RemoveTopMost(hwnd);
            _borderOverlayManager.RemoveBorder(hwnd);
            if (title != null)
                _toastManager.Show("已取消置顶", title, ToastType.Unpin);
        }, null);
    }

    // ================================================================
    // 拖拽感知
    // ================================================================

    /// <summary>
    /// 窗口拖拽开始。
    /// 设置标记，位置同步定时器可利用此标记提高同步频率。
    /// </summary>
    private void OnMoveSizeStart(
        IntPtr hWinEventHook, uint eventType, IntPtr hwnd,
        int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
    {
        if (!_topMostManager.IsPinned(hwnd))
            return;

        _isDragging = true;
    }

    /// <summary>
    /// 窗口拖拽结束。
    /// 清除标记，并执行最终位置同步以确保边框精确定位。
    /// </summary>
    private void OnMoveSizeEnd(
        IntPtr hWinEventHook, uint eventType, IntPtr hwnd,
        int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
    {
        if (!_topMostManager.IsPinned(hwnd))
            return;

        _isDragging = false;

        // 最终位置同步
        _borderOverlayManager.UpdatePosition(hwnd);
    }

    // ================================================================
    // 位置同步定时器（兜底）
    // ================================================================

    /// <summary>
    /// 每 100ms 同步一次所有置顶窗口的边框位置。
    /// 纯 O(n) 操作，n = 置顶窗口数量（通常 1-5 个），CPU 影响可以忽略。
    /// 作为 WinEventHook 的兜底，确保不遗漏位置更新。
    /// </summary>
    private void OnPositionSyncTick(object? sender, EventArgs e)
    {
        if (_isExiting) return;

        foreach (var kvp in _topMostManager.GetAllPinnedWindows())
        {
            var hwnd = kvp.Key;

            // 检查窗口是否仍然有效
            if (!User32.IsWindow(hwnd) || !User32.IsWindowVisible(hwnd))
            {
                // 窗口已关闭或隐藏，自动清理
                _borderOverlayManager.RemoveBorder(hwnd);
                _topMostManager.RemoveTopMost(hwnd);
                continue;
            }

            // 同步边框位置
            _borderOverlayManager.UpdatePosition(hwnd);
        }
    }

    // ================================================================
    // 快捷键处理
    // ================================================================

    private void OnHotkeyPressed(object? sender, EventArgs e)
    {
        try
        {
            var hwnd = User32.GetForegroundWindow();
            if (hwnd == IntPtr.Zero)
                return;

            if (!User32.IsWindow(hwnd) || !User32.IsWindowVisible(hwnd))
                return;

            if (_topMostManager.IsPinned(hwnd))
            {
                var title = _topMostManager.GetWindowTitle(hwnd);
                _topMostManager.RemoveTopMost(hwnd);
                _borderOverlayManager.RemoveBorder(hwnd);
                _toastManager.Show("已取消置顶", title ?? "", ToastType.Unpin);
            }
            else
            {
                var title = GetWindowTitle(hwnd);
                _topMostManager.SetTopMost(hwnd);
                _borderOverlayManager.AddBorder(hwnd);
                _toastManager.Show("已置顶", title ?? "", ToastType.Pin);
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Hotkey error: {ex.Message}");
        }
    }

    private static string? GetWindowTitle(IntPtr hwnd)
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

    private void RegisterHotkeyFromConfig()
    {
        try
        {
            _hotkeyManager.Unregister();
            _hotkeyManager.Register(_config.Hotkey);
        }
        catch (Exception ex)
        {
            _toastManager.Show("快捷键注册失败", ex.Message, ToastType.Warning);
        }
    }

    // ================================================================
    // 托盘菜单事件
    // ================================================================

    private void OnModifyHotkeyClicked(object? sender, EventArgs e)
    {
        using var form = new HotkeySettingForm(_config.Hotkey);
        if (form.ShowDialog() == DialogResult.OK)
        {
            _config.Hotkey = form.SelectedHotkey;
            _configManager.Save(_config);
            RegisterHotkeyFromConfig();
        }
    }

    private void OnToggleAutoStartupClicked(object? sender, EventArgs e)
    {
        _config.AutoStartup = !_config.AutoStartup;
        if (_config.AutoStartup)
            _startupManager.Enable();
        else
            _startupManager.Disable();

        _configManager.Save(_config);
        _trayManager.SetAutoStartupChecked(_config.AutoStartup);
    }

    private void OnCancelAllClicked(object? sender, EventArgs e)
    {
        foreach (var kvp in _topMostManager.GetAllPinnedWindows())
        {
            _borderOverlayManager.RemoveBorder(kvp.Key);
        }
        _topMostManager.ClearAll();
        _toastManager.Show("已取消所有置顶", "", ToastType.Unpin);
    }

    private void OnExitClicked(object? sender, EventArgs e)
    {
        Application.Exit();
    }

    // ================================================================
    // 程序退出清理
    // ================================================================

    private void OnApplicationExit(object? sender, EventArgs e)
    {
        if (_isExiting) return;
        _isExiting = true;

        // 停止定时器
        _positionSyncTimer.Stop();
        _positionSyncTimer.Dispose();

        // 恢复所有窗口为非置顶
        _topMostManager.ClearAll();

        // 销毁所有边框窗口
        _borderOverlayManager.RemoveAll();

        // 注销全局快捷键
        _hotkeyManager.Unregister();

        // 卸载所有 WinEvent 钩子
        foreach (var hook in _eventHooks)
        {
            if (hook != IntPtr.Zero)
                User32.UnhookWinEvent(hook);
        }
        _eventHooks.Clear();

        // 释放委托引用
        _locationDelegate = null;
        _destroyDelegate = null;
        _hideDelegate = null;
        _moveSizeStartDelegate = null;
        _moveSizeEndDelegate = null;

        // 清理托盘
        _trayManager.Dispose();

        // 销毁隐藏窗口
        _hiddenWindow.Dispose();
    }
}
