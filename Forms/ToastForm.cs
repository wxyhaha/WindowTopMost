using WindowTopMost.Managers;
using WindowTopMost.NativeMethods;

namespace WindowTopMost.Forms;

/// <summary>
/// 右下角 Toast 通知窗口。
/// 深色圆角背景；一般通知停留 1 秒，警告停留 6 秒。
/// </summary>
internal sealed class ToastForm : Form
{
    private readonly System.Windows.Forms.Timer _closeTimer;
    private bool _isClosing;
    private readonly CancellationTokenSource _animation = new();
    private readonly Rectangle _workingArea;
    private readonly ToastType _type;
    private readonly Panel _accentPanel;
    private readonly Label _iconLabel;
    private readonly Label _titleLabel;
    private readonly Label _msgLabel;
    private readonly Font _iconFont;
    private readonly Font _titleFont;
    private readonly Font _msgFont;

    private static readonly Color ToastBackground = Color.FromArgb(32, 32, 32);
    private static readonly Color AccentBlue = Color.FromArgb(0, 102, 204);

    public ToastForm(string title, string message, ToastType type)
    {
        _type = type;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96F, 96F);
        Text = "";
        BackColor = ToastBackground;

        _workingArea = Screen.FromHandle(User32.GetForegroundWindow()).WorkingArea;
        // 先定位到目标显示器工作区内，确保 OnLoad 时 DeviceDpi 对应该显示器。
        Location = _workingArea.Location;
        Size = new Size(360, type == ToastType.Warning ? 110 : 72);

        string icon = type switch
        {
            ToastType.Warning => "⚠️",
            _ => "📌",
        };

        _iconFont = new Font("Segoe UI Emoji", 18, FontStyle.Regular);
        _titleFont = new Font("Segoe UI", 11, FontStyle.Regular);
        _msgFont = new Font("Segoe UI", 9, FontStyle.Regular);

        _accentPanel = new Panel { BackColor = AccentBlue };
        _iconLabel = new Label
        {
            Text = icon,
            Font = _iconFont,
            TextAlign = ContentAlignment.MiddleCenter,
            BackColor = Color.Transparent,
            ForeColor = Color.White,
        };
        _titleLabel = new Label
        {
            Text = title,
            Font = _titleFont,
            ForeColor = Color.White,
            BackColor = Color.Transparent,
            AutoEllipsis = true,
            TextAlign = ContentAlignment.MiddleLeft,
        };
        _msgLabel = new Label
        {
            Text = message,
            Font = _msgFont,
            ForeColor = Color.FromArgb(200, 200, 200),
            BackColor = Color.Transparent,
            AutoEllipsis = true,
            TextAlign = ContentAlignment.TopLeft,
        };

        Controls.Add(_accentPanel);
        Controls.Add(_iconLabel);
        Controls.Add(_titleLabel);
        Controls.Add(_msgLabel);

        // 点击任意子控件区域均可关闭通知
        EventHandler closeHandler = (_, _) => StartClosing();
        Click += closeHandler;
        _accentPanel.Click += closeHandler;
        _iconLabel.Click += closeHandler;
        _titleLabel.Click += closeHandler;
        _msgLabel.Click += closeHandler;

        // 自动关闭
        _closeTimer = new System.Windows.Forms.Timer { Interval = type == ToastType.Warning ? 6000 : 1000 };
        _closeTimer.Tick += (_, _) => StartClosing();
        _closeTimer.Start();
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        ApplyDpiLayout();

        // DWM 圆角
        int cornerPreference = DWM.DWMWCP_ROUNDSMALL;
        DwmApi.DwmSetWindowAttribute(
            Handle, DWM.DWMWA_WINDOW_CORNER_PREFERENCE,
            ref cornerPreference, sizeof(int));

        // 淡入
        Opacity = 0;
        _ = FadeIn();
    }

    private void ApplyDpiLayout()
    {
        float scale = DeviceDpi / 96f;
        int width = (int)Math.Round(360 * scale);
        int minHeight = (int)Math.Round((_type == ToastType.Warning ? 110 : 72) * scale);
        int barWidth = Math.Max(3, (int)Math.Round(4 * scale));
        int padX = (int)Math.Round(16 * scale);
        int iconSize = Math.Max((int)Math.Round(36 * scale), _iconFont.Height + 4);
        int textX = padX + iconSize + (int)Math.Round(8 * scale);
        int textWidth = Math.Max(120, width - textX - (int)Math.Round(12 * scale));
        int topPad = (int)Math.Round(10 * scale);
        int titleH = Math.Max((int)Math.Round(22 * scale), _titleFont.Height + 2);
        int gap = (int)Math.Round(2 * scale);
        int msgMinLines = _type == ToastType.Warning ? 3 : 1;
        int msgH = Math.Max((int)Math.Round((_type == ToastType.Warning ? 66 : 28) * scale), _msgFont.Height * msgMinLines + 4);
        int height = Math.Max(minHeight, topPad * 2 + titleH + gap + msgH);
        int margin = (int)Math.Round(16 * scale);

        _accentPanel.SetBounds(0, 0, barWidth, height);
        _iconLabel.SetBounds(padX, (height - iconSize) / 2, iconSize, iconSize);
        _titleLabel.SetBounds(textX, topPad, textWidth, titleH);
        _msgLabel.SetBounds(textX, topPad + titleH + gap, textWidth, height - (topPad + titleH + gap) - topPad);

        Size = new Size(width, height);
        Location = new Point(_workingArea.Right - width - margin, _workingArea.Bottom - height - margin);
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

    protected override bool ShowWithoutActivation => true;

    private async Task FadeIn()
    {
        try
        {
            while (!_isClosing && !IsDisposed && Opacity < 0.95)
            {
                Opacity += 0.15;
                await Task.Delay(20, _animation.Token);
            }
            if (!_isClosing && !IsDisposed) Opacity = 1.0;
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { AppLog.Write("通知淡入失败", ex); }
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
                await Task.Delay(20, _animation.Token);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { AppLog.Write("通知淡出失败", ex); }

        if (!IsDisposed)
            Close();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            _animation.Cancel();
            _animation.Dispose();
            _closeTimer.Dispose();
            _iconFont.Dispose();
            _titleFont.Dispose();
            _msgFont.Dispose();
        }
        base.Dispose(disposing);
    }
}
