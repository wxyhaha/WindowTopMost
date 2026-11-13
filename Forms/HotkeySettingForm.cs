using WindowTopMost.NativeMethods;

namespace WindowTopMost.Forms;

internal sealed class HotkeySettingForm : Form
{
    private readonly TextBox _display;
    private readonly Label _error;
    private readonly Button _save;
    private Hotkey _selection;

    public HotkeySettingForm(string current, Func<string, string?> save)
    {
        Text = "修改快捷键";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        MinimumSize = new Size(440, 220);
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(20), ColumnCount = 1, RowCount = 5,
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(new Label { Text = "点击输入框，按下修饰键和普通键：", AutoSize = true, Margin = new Padding(0, 0, 0, 6) });
        _display = new TextBox { ReadOnly = true, Dock = DockStyle.Fill, ShortcutsEnabled = false, Margin = new Padding(0, 0, 0, 6) };
        layout.Controls.Add(_display);
        layout.Controls.Add(new Label { Text = "支持 Ctrl / Alt / Shift / Win；单按 Backspace 清除。", AutoSize = true, Margin = new Padding(0, 0, 0, 6) });
        _error = new Label { ForeColor = Color.Firebrick, Dock = DockStyle.Fill, AutoSize = true, MinimumSize = new Size(380, 32) };
        layout.Controls.Add(_error);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Margin = new Padding(0, 8, 0, 0) };
        var cancel = new Button { Text = "取消", DialogResult = DialogResult.Cancel, AutoSize = true };
        _save = new Button { Text = "保存", AutoSize = true };
        _save.Click += (_, _) =>
        {
            if (!_selection.IsValid) return;
            _error.Text = save(_selection.ToString()) ?? "";
            if (_error.Text.Length == 0) { DialogResult = DialogResult.OK; Close(); }
        };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(_save);
        layout.Controls.Add(buttons);
        Controls.Add(layout);
        CancelButton = cancel;
        Hotkey.TryParse(current, out _selection);
        UpdateDisplay();
        Shown += (_, _) => _display.Focus();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (!_display.Focused) return base.ProcessCmdKey(ref msg, keyData);
        var key = keyData & Keys.KeyCode;
        HotkeyModifiers modifiers = 0;
        if ((keyData & Keys.Control) != 0) modifiers |= HotkeyModifiers.MOD_CONTROL;
        if ((keyData & Keys.Alt) != 0) modifiers |= HotkeyModifiers.MOD_ALT;
        if ((keyData & Keys.Shift) != 0) modifiers |= HotkeyModifiers.MOD_SHIFT;
        if ((User32.GetAsyncKeyState((int)Keys.LWin) & 0x8000) != 0 ||
            (User32.GetAsyncKeyState((int)Keys.RWin) & 0x8000) != 0)
            modifiers |= HotkeyModifiers.MOD_WIN;
        if (modifiers == 0 && key is Keys.Escape or Keys.Tab)
            return base.ProcessCmdKey(ref msg, keyData);
        if (modifiers == 0 && key == Keys.Back) _selection = default;
        else if (Hotkey.IsModifier(key) || Hotkey.IsNonHotkeyKey(key)) return true;
        else _selection = new Hotkey(modifiers, key);
        UpdateDisplay();
        return true;
    }

    private void UpdateDisplay()
    {
        _display.Text = _selection.Key == Keys.None ? "" : _selection.ToString();
        _save.Enabled = _selection.IsValid;
        _error.Text = _selection.IsValid || _selection.Key == Keys.None ? "" : "请同时按下至少一个修饰键。";
    }
}
