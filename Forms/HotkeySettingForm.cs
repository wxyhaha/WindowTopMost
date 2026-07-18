namespace WindowTopMost.Forms;

/// <summary>
/// 快捷键设置对话框。
/// 用户按下新的组合键后保存，支持 Ctrl/Alt/Shift/Win + 任意键。
/// </summary>
internal sealed class HotkeySettingForm : Form
{
    private readonly Label _instructionLabel;
    private readonly Panel _hotkeyPanel;
    private readonly Label _hotkeyDisplay;
    private readonly Label _hintLabel;
    private readonly Button _saveButton;
    private readonly Button _cancelButton;

    private Keys _modifiers = Keys.None;
    private Keys _mainKey = Keys.None;

    /// <summary>
    /// 用户选择的快捷键字符串，如 "Ctrl+Alt+T"。
    /// 仅在 DialogResult == OK 时有意义。
    /// </summary>
    public string SelectedHotkey { get; private set; } = "";

    public HotkeySettingForm(string currentHotkey)
    {
        Text = "修改快捷键";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(380, 200);
        KeyPreview = true;

        _instructionLabel = new Label
        {
            Text = "请在下方按下新的快捷键组合：",
            Location = new Point(20, 16),
            Size = new Size(340, 20),
            Font = new Font("Segoe UI", 10, FontStyle.Regular),
        };

        // 快捷键显示区域（模拟输入框）
        _hotkeyPanel = new Panel
        {
            Location = new Point(20, 48),
            Size = new Size(340, 40),
            BackColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle,
        };

        _hotkeyDisplay = new Label
        {
            Text = currentHotkey,
            Location = new Point(8, 0),
            Size = new Size(324, 40),
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", 14, FontStyle.Bold),
            ForeColor = Color.FromArgb(0, 102, 204),
            AutoEllipsis = true,
        };
        _hotkeyPanel.Controls.Add(_hotkeyDisplay);

        _hintLabel = new Label
        {
            Text = "按 Esc 取消 / 按 Backspace 清除",
            Location = new Point(20, 96),
            Size = new Size(340, 16),
            Font = new Font("Segoe UI", 8, FontStyle.Regular),
            ForeColor = Color.Gray,
        };

        _saveButton = new Button
        {
            Text = "保存",
            Location = new Point(196, 128),
            Size = new Size(75, 30),
            Enabled = false,
        };
        _saveButton.Click += (s, e) =>
        {
            SelectedHotkey = FormatHotkey();
            DialogResult = DialogResult.OK;
            Close();
        };

        _cancelButton = new Button
        {
            Text = "取消",
            Location = new Point(280, 128),
            Size = new Size(75, 30),
        };
        _cancelButton.Click += (s, e) =>
        {
            DialogResult = DialogResult.Cancel;
            Close();
        };

        Controls.Add(_instructionLabel);
        Controls.Add(_hotkeyPanel);
        Controls.Add(_hintLabel);
        Controls.Add(_saveButton);
        Controls.Add(_cancelButton);

        // 如果已有快捷键，预填充并启用保存按钮
        if (!string.IsNullOrEmpty(currentHotkey))
        {
            ParseCurrentHotkey(currentHotkey);
            UpdateDisplay();
        }
    }

    /// <summary>
    /// 捕获按键输入。
    /// </summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        e.SuppressKeyPress = true;

        // Esc → 取消
        if (e.KeyCode == Keys.Escape)
        {
            DialogResult = DialogResult.Cancel;
            Close();
            return;
        }

        // Backspace → 清除
        if (e.KeyCode == Keys.Back || e.KeyCode == Keys.Delete)
        {
            _modifiers = Keys.None;
            _mainKey = Keys.None;
            UpdateDisplay();
            return;
        }

        // Tab/Enter 不处理（让焦点移动到按钮）
        if (e.KeyCode == Keys.Tab || e.KeyCode == Keys.Enter)
        {
            e.SuppressKeyPress = false;
            base.OnKeyDown(e);
            return;
        }

        // 更新修饰键
        _modifiers = e.Modifiers;

        // 获取非修饰键
        var keyCode = e.KeyCode;
        if (IsModifierKey(keyCode))
        {
            // 只按了修饰键，不设置主键
        }
        else
        {
            _mainKey = keyCode;
        }

        UpdateDisplay();
        base.OnKeyDown(e);
    }

    /// <summary>
    /// 判断是否为纯修饰键（不单独作为快捷键的主键）。
    /// </summary>
    private static bool IsModifierKey(Keys key)
    {
        return key is Keys.ControlKey or Keys.Menu or Keys.ShiftKey
            or Keys.LWin or Keys.RWin
            or Keys.Control or Keys.Alt or Keys.Shift;
    }

    /// <summary>
    /// 更新显示和保存按钮状态。
    /// </summary>
    private void UpdateDisplay()
    {
        if (_mainKey == Keys.None && _modifiers == Keys.None)
        {
            _hotkeyDisplay.Text = "按下快捷键...";
            _hotkeyDisplay.ForeColor = Color.Gray;
            _saveButton.Enabled = false;
        }
        else if (_mainKey == Keys.None)
        {
            _hotkeyDisplay.Text = "请继续按下普通键...";
            _hotkeyDisplay.ForeColor = Color.Gray;
            _saveButton.Enabled = false;
        }
        else
        {
            _hotkeyDisplay.Text = FormatHotkey();
            _hotkeyDisplay.ForeColor = Color.FromArgb(0, 102, 204);
            _saveButton.Enabled = true;
        }
    }

    /// <summary>
    /// 将当前选择的按键格式化为 "Ctrl+Alt+T" 格式。
    /// </summary>
    private string FormatHotkey()
    {
        var parts = new List<string>();

        if (_modifiers.HasFlag(Keys.Control))
            parts.Add("Ctrl");
        if (_modifiers.HasFlag(Keys.Alt))
            parts.Add("Alt");
        if (_modifiers.HasFlag(Keys.Shift))
            parts.Add("Shift");
        if (_modifiers.HasFlag(Keys.LWin) || _modifiers.HasFlag(Keys.RWin))
            parts.Add("Win");

        if (_mainKey != Keys.None)
            parts.Add(KeyName(_mainKey));

        return string.Join("+", parts);
    }

    /// <summary>
    /// 从当前快捷键字符串解析出修饰键和主键。
    /// </summary>
    private void ParseCurrentHotkey(string hotkey)
    {
        _modifiers = Keys.None;
        _mainKey = Keys.None;

        var parts = hotkey.Split('+', StringSplitOptions.TrimEntries);
        foreach (var part in parts)
        {
            switch (part.ToLower())
            {
                case "ctrl":
                case "control":
                    _modifiers |= Keys.Control;
                    break;
                case "alt":
                    _modifiers |= Keys.Alt;
                    break;
                case "shift":
                    _modifiers |= Keys.Shift;
                    break;
                case "win":
                case "windows":
                    _modifiers |= Keys.LWin;
                    break;
                default:
                    _mainKey = ParseKeyName(part);
                    break;
            }
        }
    }

    /// <summary>
    /// 将键名（如 "T", "F1", "Left"）解析为 Keys 枚举值。
    /// </summary>
    private static Keys ParseKeyName(string name)
    {
        if (name.Length == 1)
        {
            char c = name[0];
            if (c >= 'A' && c <= 'Z')
                return (Keys)c;
            if (c >= '0' && c <= '9')
                return (Keys)c;
        }

        return name.ToLower() switch
        {
            "f1" => Keys.F1, "f2" => Keys.F2, "f3" => Keys.F3,
            "f4" => Keys.F4, "f5" => Keys.F5, "f6" => Keys.F6,
            "f7" => Keys.F7, "f8" => Keys.F8, "f9" => Keys.F9,
            "f10" => Keys.F10, "f11" => Keys.F11, "f12" => Keys.F12,
            "escape" or "esc" => Keys.Escape,
            "tab" => Keys.Tab,
            "space" => Keys.Space,
            "backspace" => Keys.Back,
            "enter" or "return" => Keys.Enter,
            "insert" or "ins" => Keys.Insert,
            "delete" or "del" => Keys.Delete,
            "home" => Keys.Home,
            "end" => Keys.End,
            "pageup" or "pgup" => Keys.PageUp,
            "pagedown" or "pgdn" => Keys.PageDown,
            "up" or "↑" => Keys.Up,
            "down" or "↓" => Keys.Down,
            "left" or "←" => Keys.Left,
            "right" or "→" => Keys.Right,
            _ => Keys.None,
        };
    }

    /// <summary>
    /// 将 Keys 枚举值转换为可读的键名。
    /// </summary>
    private static string KeyName(Keys key)
    {
        // 字母键
        if (key >= Keys.A && key <= Keys.Z)
            return key.ToString();
        // 数字键
        if (key >= Keys.D0 && key <= Keys.D9)
            return ((char)('0' + (key - Keys.D0))).ToString();
        // 小键盘数字
        if (key >= Keys.NumPad0 && key <= Keys.NumPad9)
            return "Num" + (key - Keys.NumPad0);

        return key switch
        {
            Keys.F1 => "F1", Keys.F2 => "F2", Keys.F3 => "F3",
            Keys.F4 => "F4", Keys.F5 => "F5", Keys.F6 => "F6",
            Keys.F7 => "F7", Keys.F8 => "F8", Keys.F9 => "F9",
            Keys.F10 => "F10", Keys.F11 => "F11", Keys.F12 => "F12",
            Keys.Escape => "Esc",
            Keys.Tab => "Tab",
            Keys.Space => "Space",
            Keys.Back => "Backspace",
            Keys.Enter => "Enter",
            Keys.Insert => "Ins",
            Keys.Delete => "Del",
            Keys.Home => "Home",
            Keys.End => "End",
            Keys.PageUp => "PgUp",
            Keys.PageDown => "PgDn",
            Keys.Up => "↑",
            Keys.Down => "↓",
            Keys.Left => "←",
            Keys.Right => "→",
            Keys.Oem1 or Keys.OemSemicolon => ";",
            Keys.Oemplus => "=",
            Keys.Oemcomma => ",",
            Keys.OemMinus => "-",
            Keys.OemPeriod => ".",
            Keys.Oem2 => "/",
            Keys.Oem3 => "`",
            Keys.Oem4 => "[",
            Keys.Oem5 => "\\",
            Keys.Oem6 => "]",
            Keys.Oem7 => "'",
            _ => key.ToString(),
        };
    }
}
