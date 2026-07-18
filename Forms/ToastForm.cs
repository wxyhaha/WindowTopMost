using WindowTopMost.Managers;
using WindowTopMost.NativeMethods;

namespace WindowTopMost.Forms;

/// <summary>
/// 右下角 Toast 通知窗口。
/// Windows 11 风格：深色圆角背景，800ms 后自动淡出消失。
/// </summary>
internal sealed class ToastForm : Form
{
    private readonly System.Windows.Forms.Timer _closeTimer;
    private bool _isClosing;

    private static readonly Color ToastBackground = Color.FromArgb(32, 32, 32);
    private static readonly Color AccentBlue = Color.FromArgb(0, 102, 204);

    public ToastForm(string title, string message, ToastType type)
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Text = "";
        BackColor = ToastBackground;

        // 尺寸与位置（右下角）
        int toastWidth = 360;
        int toastHeight = 72;
        var workingArea = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1080);
        Location = new Point(
            workingArea.Right - toastWidth - 16,
            workingArea.Bottom - toastHeight - 16);
        Size = new Size(toastWidth, toastHeight);

        // 图标
        string icon = type switch
        {
            ToastType.Pin => "📌",
            ToastType.Unpin => "📌",
            ToastType.Warning => "⚠️",
            _ => "📌",
        };

        // 蓝色装饰条（左边竖条）
        var accentPanel = new Panel
        {
            Location = new Point(0, 0),
            Size = new Size(4, toastHeight),
            BackColor = AccentBlue,
        };

        var iconLabel = new Label
        {
            Text = icon,
            Font = new Font("Segoe UI Emoji", 18, FontStyle.Regular),
            Location = new Point(16, 16),
            Size = new Size(36, 36),
            TextAlign = ContentAlignment.MiddleCenter,
            BackColor = Color.Transparent,
            ForeColor = Color.White,
        };

        var titleLabel = new Label
        {
            Text = title,
            Font = new Font("Segoe UI", 11, FontStyle.Regular),
            ForeColor = Color.White,
            BackColor = Color.Transparent,
            Location = new Point(58, 10),
            Size = new Size(toastWidth - 70, 22),
            TextAlign = ContentAlignment.MiddleLeft,
        };

        var msgLabel = new Label
        {
            Text = message,
            Font = new Font("Segoe UI", 9, FontStyle.Regular),
            ForeColor = Color.FromArgb(200, 200, 200),
            BackColor = Color.Transparent,
            Location = new Point(58, 34),
            Size = new Size(toastWidth - 70, 22),
            TextAlign = ContentAlignment.MiddleLeft,
        };

        Controls.Add(accentPanel);
        Controls.Add(iconLabel);
        Controls.Add(titleLabel);
        Controls.Add(msgLabel);

        // 点击关闭
        Click += (_, _) => StartClosing();

        // 自动关闭
        _closeTimer = new System.Windows.Forms.Timer { Interval = 800 };
        _closeTimer.Tick += (_, _) => StartClosing();
        _closeTimer.Start();
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);

        // DWM 圆角
        int cornerPreference = DWM.DWMWCP_ROUNDSMALL;
        DwmApi.DwmSetWindowAttribute(
            Handle, DWM.DWMWA_WINDOW_CORNER_PREFERENCE,
            ref cornerPreference, sizeof(int));

        // 淡入
        Opacity = 0;
        _ = FadeIn();
    }

    /// <summary>
    /// 扩展样式：工具窗口 + 不激活。
    /// </summary>
    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= (int)(
                ExtendedWindowStyles.WS_EX_TOOLWINDOW |
                ExtendedWindowStyles.WS_EX_NOACTIVATE);
            return cp;
        }
    }

    private async Task FadeIn()
    {
        try
        {
            while (Opacity < 0.95)
            {
                Opacity += 0.15;
                await Task.Delay(20);
            }
            Opacity = 1.0;
        }
        catch { }
    }

    private async void StartClosing()
    {
        if (_isClosing) return;
        _isClosing = true;
        _closeTimer.Stop();

        try
        {
            while (Opacity > 0.05)
            {
                Opacity -= 0.12;
                await Task.Delay(20);
            }
        }
        catch { }

        if (!IsDisposed)
            Close();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _closeTimer.Dispose();
        base.Dispose(disposing);
    }
}
