using WindowTopMost.NativeMethods;

namespace WindowTopMost;

/// <summary>显示、配置和注册共用同一组修饰键与虚拟键码。</summary>
internal readonly record struct Hotkey(HotkeyModifiers Modifiers, Keys Key)
{
    public bool IsValid => Modifiers != 0 &&
        (Modifiers & ~(HotkeyModifiers.MOD_CONTROL | HotkeyModifiers.MOD_ALT |
            HotkeyModifiers.MOD_SHIFT | HotkeyModifiers.MOD_WIN)) == 0 &&
        !IsNonHotkeyKey(Key) && Enum.IsDefined(Key) && !IsModifier(Key);

    public static bool IsNonHotkeyKey(Keys key) => (int)key switch
    {
        <= 0 or >= 255 => true,
        >= 1 and <= 6 => true,                    // 鼠标按键与 Cancel
        >= 0x15 and <= 0x1F and not 0x1B => true, // IME 控制键（保留 Escape 0x1B）
        0xE5 or 0xE7 or 0xFC => true,             // ProcessKey / Packet / NoName
        _ => false,
    };

    public static bool IsModifier(Keys key) => key is Keys.ControlKey or Keys.LControlKey or Keys.RControlKey
        or Keys.Menu or Keys.LMenu or Keys.RMenu or Keys.ShiftKey or Keys.LShiftKey or Keys.RShiftKey
        or Keys.LWin or Keys.RWin;

    public static bool TryParse(string? text, out Hotkey hotkey)
    {
        hotkey = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        HotkeyModifiers modifiers = 0;
        Keys key = Keys.None;
        foreach (var part in text.Split('+', StringSplitOptions.TrimEntries))
        {
            var modifier = part.ToLowerInvariant() switch
            {
                "ctrl" or "control" => HotkeyModifiers.MOD_CONTROL,
                "alt" => HotkeyModifiers.MOD_ALT,
                "shift" => HotkeyModifiers.MOD_SHIFT,
                "win" or "windows" => HotkeyModifiers.MOD_WIN,
                _ => (HotkeyModifiers)0,
            };
            if (modifier != 0) { modifiers |= modifier; continue; }
            if (key != Keys.None || !TryParseKey(part, out key) || key == Keys.None || IsModifier(key)) return false;
        }
        hotkey = new(modifiers, key);
        return hotkey.IsValid;
    }

    private static bool TryParseKey(string text, out Keys key)
    {
        key = text.ToLowerInvariant() switch
        {
            "esc" => Keys.Escape, "backspace" => Keys.Back,
            "ins" => Keys.Insert, "del" => Keys.Delete,
            "pgup" => Keys.PageUp, "pgdn" => Keys.PageDown,
            "↑" => Keys.Up, "↓" => Keys.Down, "←" => Keys.Left, "→" => Keys.Right,
            ";" => Keys.OemSemicolon, "=" => Keys.Oemplus, "," => Keys.Oemcomma,
            "-" => Keys.OemMinus, "." => Keys.OemPeriod, "/" => Keys.OemQuestion,
            "`" => Keys.Oemtilde, "[" => Keys.OemOpenBrackets, "\\" => Keys.OemPipe,
            "]" => Keys.OemCloseBrackets, "'" => Keys.OemQuotes,
            "prtsc" => Keys.PrintScreen, "break" => Keys.Pause, "*" => Keys.Multiply,
            _ => Keys.None,
        };
        if (key != Keys.None) return true;
        if (text.Length == 1 && char.IsAsciiDigit(text[0]))
        { key = Keys.D0 + (text[0] - '0'); return true; }
        if (text.Length == 4 && text.StartsWith("num", StringComparison.OrdinalIgnoreCase) && char.IsAsciiDigit(text[3]))
        { key = Keys.NumPad0 + (text[3] - '0'); return true; }
        return text.Length > 0 && char.IsAsciiLetter(text[0]) && !text.Contains(',') &&
            Enum.TryParse(text, true, out key) && Enum.IsDefined(key);
    }

    public override string ToString()
    {
        var parts = new List<string>();
        if (Modifiers.HasFlag(HotkeyModifiers.MOD_CONTROL)) parts.Add("Ctrl");
        if (Modifiers.HasFlag(HotkeyModifiers.MOD_ALT)) parts.Add("Alt");
        if (Modifiers.HasFlag(HotkeyModifiers.MOD_SHIFT)) parts.Add("Shift");
        if (Modifiers.HasFlag(HotkeyModifiers.MOD_WIN)) parts.Add("Win");
        parts.Add(Key switch
        {
            >= Keys.D0 and <= Keys.D9 => ((int)Key - (int)Keys.D0).ToString(),
            >= Keys.NumPad0 and <= Keys.NumPad9 => "Num" + ((int)Key - (int)Keys.NumPad0),
            Keys.OemSemicolon => ";",
            Keys.Oemplus => "=",
            Keys.Oemcomma => ",",
            Keys.OemMinus => "-",
            Keys.OemPeriod => ".",
            Keys.OemQuestion => "/",
            Keys.Oemtilde => "`",
            Keys.OemOpenBrackets => "[",
            Keys.OemPipe => "\\",
            Keys.OemCloseBrackets => "]",
            Keys.OemQuotes => "'",
            Keys.Escape => "Esc",
            Keys.Back => "Backspace",
            Keys.Insert => "Ins",
            Keys.Delete => "Del",
            Keys.PageUp => "PgUp",
            Keys.PageDown => "PgDn",
            Keys.Up => "↑",
            Keys.Down => "↓",
            Keys.Left => "←",
            Keys.Right => "→",
            Keys.PrintScreen => "PrtSc",
            Keys.Pause => "Break",
            Keys.Multiply => "*",
            Keys.Enter => "Enter",
            _ => Key.ToString(),
        });
        return string.Join("+", parts);
    }
}
