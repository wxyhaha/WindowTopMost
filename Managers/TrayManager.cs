namespace WindowTopMost.Managers;

/// <summary>
/// 系统托盘管理器。
/// 负责托盘图标的显示、右键菜单、事件分发。
/// </summary>
internal class TrayManager : IDisposable
{
    private readonly NotifyIcon _trayIcon;
    private readonly Icon _icon;
    private readonly ContextMenuStrip _contextMenu;
    private readonly ToolStripMenuItem _modifyHotkeyItem;
    private readonly ToolStripMenuItem _autoStartupItem;
    private readonly ToolStripMenuItem _cancelAllItem;
    private readonly ToolStripMenuItem _exitItem;

    private bool _disposed;

    /// <summary>修改快捷键</summary>
    public event EventHandler? ModifyHotkeyClicked;
    /// <summary>切换开机启动</summary>
    public event EventHandler? ToggleAutoStartupClicked;
    /// <summary>取消所有置顶</summary>
    public event EventHandler? CancelAllClicked;
    /// <summary>退出程序</summary>
    public event EventHandler? ExitClicked;

    public TrayManager()
    {
        _contextMenu = new ContextMenuStrip();

        _modifyHotkeyItem = new ToolStripMenuItem("修改快捷键");
        _autoStartupItem = new ToolStripMenuItem("开机启动");
        _cancelAllItem = new ToolStripMenuItem("取消所有置顶");
        _exitItem = new ToolStripMenuItem("退出");

        // 分隔线
        _contextMenu.Items.Add(_modifyHotkeyItem);
        _contextMenu.Items.Add(new ToolStripSeparator());
        _contextMenu.Items.Add(_autoStartupItem);
        _contextMenu.Items.Add(new ToolStripSeparator());
        _contextMenu.Items.Add(_cancelAllItem);
        _contextMenu.Items.Add(new ToolStripSeparator());
        _contextMenu.Items.Add(_exitItem);

        // 事件
        _modifyHotkeyItem.Click += (s, e) => ModifyHotkeyClicked?.Invoke(this, EventArgs.Empty);
        _autoStartupItem.Click += (s, e) => ToggleAutoStartupClicked?.Invoke(this, EventArgs.Empty);
        _cancelAllItem.Click += (s, e) => CancelAllClicked?.Invoke(this, EventArgs.Empty);
        _exitItem.Click += (s, e) => ExitClicked?.Invoke(this, EventArgs.Empty);

        // 托盘图标
        _trayIcon = new NotifyIcon
        {
            ContextMenuStrip = _contextMenu,
            Text = "WindowTopMost - 窗口置顶工具",
            Visible = false,
        };

        // 使用自定义推针图标
        _icon = IconHelper.CreateAppIcon();
        _trayIcon.Icon = _icon;
    }

    /// <summary>
    /// 显示托盘图标。
    /// </summary>
    public void Show()
    {
        _trayIcon.Visible = true;
    }

    /// <summary>
    /// 设置开机启动菜单项的选中状态。
    /// </summary>
    public void SetAutoStartupChecked(bool enabled)
    {
        _autoStartupItem.Checked = enabled;
        _autoStartupItem.Text = "开机启动";
    }

    /// <summary>
    /// 清理资源。
    /// </summary>
    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _icon.Dispose();
            _contextMenu.Dispose();
        }
    }
}
