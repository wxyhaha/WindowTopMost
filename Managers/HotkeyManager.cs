using System.Runtime.InteropServices;
using WindowTopMost.NativeMethods;

namespace WindowTopMost.Managers;

/// <summary>
/// 全局快捷键管理器。
/// 封装 RegisterHotKey / UnregisterHotKey，支持从 "Ctrl+Alt+T" 格式字符串解析。
/// </summary>
internal class HotkeyManager
{
    // 固定热键 ID（程序中只用这一个热键）
    private const int HotkeyId = 1;

    private readonly IntPtr _sinkHwnd;
    private bool _registered;

    /// <summary>
    /// 快捷键注册失败时触发，参数为错误描述。
    /// </summary>
    public event Action<string>? RegisterFailed;

    /// <summary>
    /// 当前已注册的快捷键字符串，如 "Ctrl+Alt+T"。
    /// </summary>
    public string? CurrentHotkey { get; private set; }

    public HotkeyManager(IntPtr sinkHwnd)
    {
        _sinkHwnd = sinkHwnd;
    }

    /// <summary>
    /// 解析并注册快捷键。
    /// 格式： "Ctrl+Alt+T"、"Ctrl+Shift+1"、"Win+E" 等。
    /// 至少需要一个修饰键（Ctrl/Alt/Shift/Win）+ 一个普通键。
    /// </summary>
    public void Register(string hotkeyStr)
    {
        if (string.IsNullOrWhiteSpace(hotkeyStr))
            throw new ArgumentException("快捷键不能为空");

        // 先注销已有注册
        if (_registered)
            Unregister();

        var parts = hotkeyStr.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
            throw new FormatException("快捷键格式错误：需要至少一个修饰键和一个普通键");

        HotkeyModifiers modifiers = 0;
        uint vk = 0;
        bool hasModifier = false;
        bool hasKey = false;

        foreach (var part in parts)
        {
            switch (part.ToLower())
            {
                case "ctrl":
                case "control":
                    modifiers |= HotkeyModifiers.MOD_CONTROL;
                    hasModifier = true;
                    break;
                case "alt":
                    modifiers |= HotkeyModifiers.MOD_ALT;
                    hasModifier = true;
                    break;
                case "shift":
                    modifiers |= HotkeyModifiers.MOD_SHIFT;
                    hasModifier = true;
                    break;
                case "win":
                case "windows":
                    modifiers |= HotkeyModifiers.MOD_WIN;
                    hasModifier = true;
                    break;
                default:
                    // 解析普通键
                    vk = ParseKeyName(part);
                    hasKey = true;
                    break;
            }
        }

        if (!hasModifier || !hasKey || vk == 0)
            throw new FormatException("快捷键格式错误：需要修饰键(Ctrl/Alt/Shift/Win) + 一个普通键");

        // 注册
        if (!User32.RegisterHotKey(_sinkHwnd, HotkeyId, modifiers, vk))
        {
            int error = Marshal.GetLastWin32Error();
            string msg = error switch
            {
                0 => "快捷键注册失败",
                1409 => "快捷键冲突，已被其他程序占用",
                _ => $"快捷键注册失败 (错误码: {error})",
            };
            _registered = false;
            var ex = new InvalidOperationException(msg);
            RegisterFailed?.Invoke(msg);
            throw ex;
        }

        _registered = true;
        CurrentHotkey = hotkeyStr;
    }

    /// <summary>
    /// 注销当前快捷键。
    /// </summary>
    public void Unregister()
    {
        if (_registered)
        {
            User32.UnregisterHotKey(_sinkHwnd, HotkeyId);
            _registered = false;
            CurrentHotkey = null;
        }
    }

    /// <summary>
    /// 将键名（如 "T"、"1"、"F5"、"Left"）解析为虚拟键码。
    /// </summary>
    private static uint ParseKeyName(string name)
    {
        if (name.Length == 1)
        {
            char c = name[0];
            // 字母 A-Z
            if (c >= 'A' && c <= 'Z')
                return (uint)c;
            // 数字 0-9
            if (c >= '0' && c <= '9')
                return (uint)c;
        }

        return name.ToLower() switch
        {
            "f1" => 0x70, "f2" => 0x71, "f3" => 0x72, "f4" => 0x73,
            "f5" => 0x74, "f6" => 0x75, "f7" => 0x76, "f8" => 0x77,
            "f9" => 0x78, "f10" => 0x79, "f11" => 0x7A, "f12" => 0x7B,
            "f13" => 0x7C, "f14" => 0x7D, "f15" => 0x7E, "f16" => 0x7F,
            "f17" => 0x80, "f18" => 0x81, "f19" => 0x82, "f20" => 0x83,
            "f21" => 0x84, "f22" => 0x85, "f23" => 0x86, "f24" => 0x87,
            "escape" or "esc" => 0x1B,
            "tab" => 0x09,
            "space" or " " => 0x20,
            "backspace" => 0x08,
            "enter" or "return" => 0x0D,
            "insert" or "ins" => 0x2D,
            "delete" or "del" => 0x2E,
            "home" => 0x24,
            "end" => 0x23,
            "pageup" or "pgup" => 0x21,
            "pagedown" or "pgdn" => 0x22,
            "up" or "↑" => 0x26,
            "down" or "↓" => 0x28,
            "left" or "←" => 0x25,
            "right" or "→" => 0x27,
            "printscreen" or "prtsc" => 0x2C,
            "scrolllock" => 0x91,
            "pause" or "break" => 0x13,
            "capslock" => 0x14,
            "numlock" => 0x90,
            // 小键盘数字
            "num0" => 0x60, "num1" => 0x61, "num2" => 0x62, "num3" => 0x63,
            "num4" => 0x64, "num5" => 0x65, "num6" => 0x66, "num7" => 0x67,
            "num8" => 0x68, "num9" => 0x69,
            "divide" or "/" => 0x6F,
            "multiply" or "*" => 0x6A,
            "subtract" or "-" => 0x6D,
            "add" or "+" => 0x6B,
            "decimal" => 0x6E,
            // OEM 键
            ";" or "oem1" or "：" => 0xBA,
            "=" or "oemplus" or "＝" => 0xBB,
            "," or "oemcomma" or "，" => 0xBC,
            "-" or "oemminus" or "－" => 0xBD,
            "." or "oemperiod" or "。" => 0xBE,
            "/" or "oem2" or "／" => 0xBF,
            "`" or "oem3" or "·" => 0xC0,
            "[" or "oem4" or "【" => 0xDB,
            "\\" or "oem5" or "、" => 0xDC,
            "]" or "oem6" or "】" => 0xDD,
            "'" or "oem7" or "’" => 0xDE,
            _ => 0,
        };
    }
}
