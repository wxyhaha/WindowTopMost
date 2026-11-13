using System.ComponentModel;
using System.Runtime.InteropServices;
using WindowTopMost.NativeMethods;

namespace WindowTopMost.Managers;

internal interface IHotkeyApi
{
    bool Register(IntPtr hwnd, int id, Hotkey hotkey, out int error);
    bool Unregister(IntPtr hwnd, int id);
}

internal sealed class Win32HotkeyApi : IHotkeyApi
{
    public bool Register(IntPtr hwnd, int id, Hotkey hotkey, out int error)
    {
        bool result = User32.RegisterHotKey(hwnd, id, hotkey.Modifiers | HotkeyModifiers.MOD_NOREPEAT, (uint)hotkey.Key);
        error = result ? 0 : Marshal.GetLastWin32Error();
        return result;
    }
    public bool Unregister(IntPtr hwnd, int id) => User32.UnregisterHotKey(hwnd, id);
}

internal sealed class HotkeyManager : IDisposable
{
    private readonly IntPtr _hwnd;
    private readonly IHotkeyApi _api;
    private int _activeId;
    private bool _suspended;
    public Hotkey? Current { get; private set; }
    public bool IsActiveId(int id) => !_suspended && _activeId != 0 && id == _activeId;

    public HotkeyManager(IntPtr hwnd, IHotkeyApi? api = null)
    { _hwnd = hwnd; _api = api ?? new Win32HotkeyApi(); }

    /// <summary>编辑快捷键期间暂时释放当前热键，避免系统拦截用户输入相同组合。</summary>
    public void Suspend()
    {
        if (_suspended || _activeId == 0 || Current == null) return;
        if (!_api.Unregister(_hwnd, _activeId))
            AppLog.Write("暂停旧快捷键失败");
        _suspended = true;
    }

    /// <summary>若编辑未变更或保存取消，恢复此前已配置的快捷键。</summary>
    public bool Resume(out string? error)
    {
        error = null;
        if (!_suspended) return true;
        _suspended = false;
        if (_activeId == 0 || Current == null) return true;
        if (_api.Register(_hwnd, _activeId, Current.Value, out int code)) return true;
        error = FormatRegisterError(code);
        AppLog.Write(error);
        _activeId = 0;
        Current = null;
        return false;
    }

    // 新旧注册并存，直到新配置成功落盘。失败不会破坏现有快捷键。
    public bool TryChange(string text, Action<string> persist, out string? error)
    {
        error = null;
        if (!Hotkey.TryParse(text, out var next))
        { error = "请选择至少一个修饰键和一个普通键。"; return false; }
        int nextId = _activeId == 1 ? 2 : 1;
        bool needsRegister = Current != next || _suspended;
        if (needsRegister && !_api.Register(_hwnd, nextId, next, out int code))
        {
            error = FormatRegisterError(code);
            AppLog.Write(error);
            return false;
        }
        try { persist(next.ToString()); }
        catch (Exception ex)
        {
            if (needsRegister) _api.Unregister(_hwnd, nextId);
            AppLog.Write("保存快捷键失败", ex);
            error = "保存配置失败，原快捷键已保留。";
            return false;
        }
        if (needsRegister)
        {
            if (!_suspended && _activeId != 0 && !_api.Unregister(_hwnd, _activeId))
                AppLog.Write("旧快捷键注销失败");
            _activeId = nextId;
            Current = next;
            _suspended = false;
        }
        return true;
    }

    private static string FormatRegisterError(int code) =>
        code == 1409 ? "快捷键已被其他程序占用，请重新选择。" :
            $"快捷键注册失败：{new Win32Exception(code).Message}（{code}）";

    public void Dispose()
    {
        _suspended = false;
        _api.Unregister(_hwnd, 1);
        _api.Unregister(_hwnd, 2);
        _activeId = 0;
        Current = null;
    }
}
