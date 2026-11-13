namespace WindowTopMost.Managers;

/// <summary>仅在最近发生移动的窗口上补偿遗漏的位置事件，静止后自动降频。</summary>
internal sealed class BorderMotionTracker
{
    public const int FrameInterval = 16;
    private const int MotionTimeout = 200;
    private readonly Dictionary<IntPtr, long> _active = new();
    private readonly Func<long> _clock;

    public BorderMotionTracker(Func<long>? clock = null) => _clock = clock ?? (() => Environment.TickCount64);
    public int Count => _active.Count;
    public bool Contains(IntPtr hwnd) => _active.ContainsKey(hwnd);
    public void Touch(IntPtr hwnd) => _active[hwnd] = _clock() + MotionTimeout;
    public void Remove(IntPtr hwnd) => _active.Remove(hwnd);
    public IntPtr[] ActiveWindows()
    {
        long now = _clock();
        foreach (var (hwnd, deadline) in _active.ToArray())
            if (now >= deadline) _active.Remove(hwnd);
        return _active.Keys.ToArray();
    }
}
