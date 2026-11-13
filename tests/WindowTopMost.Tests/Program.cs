using System.Runtime.InteropServices;
using WindowTopMost;
using WindowTopMost.Forms;
using WindowTopMost.Managers;
using WindowTopMost.NativeMethods;

internal static class Program
{
    private static int _passed;
    private static int _failed;

    [STAThread]
    private static int Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        IntPtr previousForeground = User32.GetForegroundWindow();
        Run("快捷键格式往返与大小写", () =>
        {
            foreach (string text in new[] { "Ctrl+Alt+T", "ctrl+alt+t", "Win+Shift+F24", "Ctrl+Num0", "Alt+Add", "Shift+↑", "Ctrl+;", "Ctrl+,", "Ctrl+.", "Ctrl+\\", "Ctrl+0", "Ctrl+Esc" })
            {
                Check(Hotkey.TryParse(text, out var key), text);
                Check(Hotkey.TryParse(key.ToString(), out var roundtrip) && key == roundtrip, text);
            }
            Check(Parse("Ctrl+;").ToString() == "Ctrl+;");
            Check(Parse("Shift+↑").ToString() == "Shift+↑");
        });
        Run("主键盘与小键盘符号不混淆", () =>
        {
            Check(Parse("Ctrl+/").Key == Keys.OemQuestion);
            Check(Parse("Ctrl+-").Key == Keys.OemMinus);
            Check(Parse("Ctrl+Divide").Key == Keys.Divide);
            Check(Parse("Ctrl+Subtract").Key == Keys.Subtract);
        });
        Run("拒绝无修饰键、多个主键与无效格式", () =>
        {
            foreach (string? text in new[] { null, "", "T", "Ctrl", "Ctrl+T+Q", "Ctrl++T", "Ctrl+NoSuchKey", "Ctrl+ControlKey", "Ctrl+999", "Ctrl+Win", "Ctrl+None+T", "Ctrl+LButton", "Ctrl+ProcessKey", "Ctrl+Packet", "Ctrl+IMEConvert" })
                Check(!Hotkey.TryParse(text, out _), text ?? "null");
        });
        Run("快捷键冲突保留原注册，不保存失败配置", () =>
        {
            var api = new FakeHotkeys();
            using var manager = new HotkeyManager((IntPtr)1, api);
            Check(manager.TryChange("Ctrl+Alt+T", _ => { }, out _));
            api.FailNext = true;
            bool saved = false;
            Check(!manager.TryChange("Ctrl+Alt+Y", _ => saved = true, out _));
            Check(!saved && manager.Current == Parse("Ctrl+Alt+T") && api.Keys.Count == 1 && manager.IsActiveId(1));
        });
        Run("保存失败注销候选注册并保留原快捷键", () =>
        {
            var api = new FakeHotkeys();
            using var manager = new HotkeyManager((IntPtr)1, api);
            Check(manager.TryChange("Ctrl+Alt+T", _ => { }, out _));
            Check(!manager.TryChange("Ctrl+Alt+Y", _ => throw new IOException("test"), out _));
            Check(manager.Current == Parse("Ctrl+Alt+T") && api.Keys.Count == 1 && api.Keys.ContainsKey(1));
        });
        Run("成功保存前保留旧注册，保存后切换消息 ID", () =>
        {
            var api = new FakeHotkeys();
            using var manager = new HotkeyManager((IntPtr)1, api);
            Check(manager.TryChange("Ctrl+Alt+T", _ => { }, out _));
            Check(manager.TryChange("Ctrl+Alt+Y", _ => Check(api.Keys.Count == 2), out _));
            Check(api.Keys.Count == 1 && manager.IsActiveId(2) && !manager.IsActiveId(1));
            Check(manager.TryChange("ctrl+alt+y", _ => { }, out _));
            Check(api.Keys.Count == 1 && manager.IsActiveId(2));
        });
        Run("编辑期间暂挂与恢复当前快捷键", () =>
        {
            var api = new FakeHotkeys();
            using var manager = new HotkeyManager((IntPtr)1, api);
            Check(manager.TryChange("Ctrl+Alt+T", _ => { }, out _));
            manager.Suspend();
            Check(api.Keys.Count == 0 && !manager.IsActiveId(1));
            Check(manager.Resume(out _) && api.Keys.Count == 1 && manager.IsActiveId(1));
            manager.Suspend();
            Check(manager.TryChange("Ctrl+Alt+T", _ => { }, out _));
            Check(api.Keys.Count == 1 && manager.Current == Parse("Ctrl+Alt+T"));
            manager.Suspend();
            Check(manager.TryChange("Ctrl+Alt+Y", _ => { }, out _));
            Check(manager.Resume(out _) && api.Keys.Count == 1 && manager.Current == Parse("Ctrl+Alt+Y"));
        });
        Run("兼容两种 JSON 属性名", () => WithDirectory(path =>
        {
            string file = Path.Combine(path, "config.json");
            foreach (string json in new[] { "{\"Hotkey\":\"Ctrl+Shift+Y\",\"AutoStartup\":true}", "{\"hotkey\":\"Ctrl+Shift+Y\",\"autoStartup\":true}" })
            {
                File.WriteAllText(file, json);
                var config = new ConfigManager(file, file).Load();
                Check(config.Hotkey == "Ctrl+Shift+Y" && config.AutoStartup);
            }
        }));
        Run("旧配置迁移、原子覆盖与临时文件清理", () => WithDirectory(path =>
        {
            string old = Path.Combine(path, "legacy.json"), file = Path.Combine(path, "user", "config.json");
            File.WriteAllText(old, "{\"hotkey\":\"Ctrl+Y\"}");
            var manager = new ConfigManager(file, old);
            Check(manager.Load().Hotkey == "Ctrl+Y" && File.Exists(file));
            manager.Save(new Config { Hotkey = "Ctrl+Z" });
            Check(manager.Load().Hotkey == "Ctrl+Z");
            Check(File.ReadAllText(file).Contains("\"hotkey\""));
            Check(Directory.GetFiles(path, "*.tmp", SearchOption.AllDirectories).Length == 0);
            Check(File.ReadAllText(old).Contains("Ctrl+Y"));
        }));
        Run("损坏配置保留原文件并报告警告", () => WithDirectory(path =>
        {
            string file = Path.Combine(path, "config.json");
            foreach (string text in new[] { "{broken", "{\"hotkey\":null}", "{\"hotkey\":\"T\"}" })
            {
                File.WriteAllText(file, text);
                var manager = new ConfigManager(file, file);
                Check(manager.Load().Hotkey == "Ctrl+Alt+T" && manager.LoadWarning != null);
                Check(File.ReadAllText(file) == text);
            }
        }));
        Run("保存被阻止时原配置不受损", () => WithDirectory(path =>
        {
            string file = Path.Combine(path, "config.json");
            var manager = new ConfigManager(file, file);
            manager.Save(new Config());
            using (var locked = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                bool failed = false;
                try { manager.Save(new Config { Hotkey = "Ctrl+Y" }); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { failed = true; }
                Check(failed);
            }
            Check(manager.Load().Hotkey == "Ctrl+Alt+T");
            Check(Directory.GetFiles(path, "*.tmp").Length == 0);
        }));
        Run("置顶 API 失败时不记录成功", () =>
        {
            var api = new FakeWindows { Fail = true };
            var manager = new TopMostManager(api);
            Check(!Await(manager.PinAsync((IntPtr)1)).Success && manager.Count == 0);
        });
        Run("核实窗口实际样式，拒绝虚假成功", () =>
        {
            var api = new FakeWindows { Ignore = true };
            long now = 1000;
            var manager = new TopMostManager(api, () => now);
            Check(!Await(manager.PinAsync((IntPtr)1)).Success && !manager.IsConfirmed((IntPtr)1));
            Check(manager.Count == 1, "超时请求仍需保留撤销记录");
            api.TopMost = true;
            Check(manager.IsStillTopMost((IntPtr)1), "允许目标窗口延迟完成请求");
            manager.Confirm((IntPtr)1);
            api.Ignore = false;
            Check(Await(manager.UnpinAsync((IntPtr)1)).Success && !api.TopMost);

            api.Ignore = true;
            Check(!Await(manager.PinAsync((IntPtr)1)).Success && !manager.IsConfirmed((IntPtr)1));
            Check(manager.PruneStaleUnconfirmed(5000).Length == 0);
            api.Ignore = false;
            Check(Await(manager.PinAsync((IntPtr)1)).Success && manager.IsConfirmed((IntPtr)1), "未确认窗口重试置顶应重新请求并确认");
            Check(Await(manager.UnpinAsync((IntPtr)1)).Success && !api.TopMost);

            api.Ignore = true;
            Check(!Await(manager.PinAsync((IntPtr)1)).Success && !manager.IsConfirmed((IntPtr)1));
            now += 6000;
            Check(manager.PruneStaleUnconfirmed(5000).SequenceEqual(new[] { (IntPtr)1 }) && manager.Count == 0, "长期拒绝置顶的超时记录应被清理");
        });
        Run("取消置顶失败保留跟踪记录", () =>
        {
            var api = new FakeWindows();
            var manager = new TopMostManager(api);
            Check(Await(manager.PinAsync((IntPtr)1)).Success);
            api.Fail = true;
            Check(!Await(manager.UnpinAsync((IntPtr)1)).Success && manager.Count == 1);
            Check(manager.ClearAll() == 1 && manager.Count == 1);
            api.Fail = false;
            Check(manager.ClearAll() == 0 && manager.Count == 0 && !api.TopMost);
        });
        Run("恢复窗口原本的置顶状态", () =>
        {
            var api = new FakeWindows { TopMost = true };
            var manager = new TopMostManager(api);
            Check(Await(manager.PinAsync((IntPtr)1)).Success);
            Check(Await(manager.UnpinAsync((IntPtr)1)).Success && api.TopMost);
        });
        Run("销毁或句柄换属后不操作新窗口", () =>
        {
            var api = new FakeWindows();
            var manager = new TopMostManager(api);
            Check(Await(manager.PinAsync((IntPtr)1)).Success);
            api.Identity = new WindowIdentity(99, 99);
            int calls = api.Calls;
            Check(Await(manager.UnpinAsync((IntPtr)1)).Success && api.Calls == calls && manager.Count == 0);
            Check(Await(manager.PinAsync((IntPtr)1)).Success);
            manager.Forget((IntPtr)1);
            calls = api.Calls;
            Check(manager.ClearAll() == 0 && api.Calls == calls);
        });
        Run("原生窗口置顶并还原", () =>
        {
            using var target = new TestForm();
            target.Show();
            Application.DoEvents();
            var manager = new TopMostManager();
            try
            {
                var result = Await(manager.PinAsync(target.Handle)); Check(result.Success, result.Error);
                Check(manager.IsStillTopMost(target.Handle));
                result = Await(manager.UnpinAsync(target.Handle)); Check(result.Success, result.Error);
                Check(!new Win32WindowApi().IsTopMost(target.Handle));
            }
            finally { manager.ClearAll(); }
        });
        Run("原生边框隐藏后重现、分层穿透样式及层级", TestOverlay);
        Run("拖动补偿按窗口独立计时，静止后自动停止", () =>
        {
            long now = 1000;
            var motion = new BorderMotionTracker(() => now);
            motion.Touch((IntPtr)1);
            now += 100;
            motion.Touch((IntPtr)2);
            Check(motion.ActiveWindows().Length == 2);
            now += 110;
            Check(motion.ActiveWindows().SequenceEqual(new[] { (IntPtr)2 }));
            motion.Remove((IntPtr)2);
            Check(motion.Count == 0);
            motion.Touch((IntPtr)3);
            now += 201;
            Check(motion.ActiveWindows().Length == 0, "遗漏结束事件也不能保持高频轮询");
        });
        Run("Direct2D 连续平移不重复绘制，缩放后重新绘制", TestLiveMovement);
        Run("原生快捷键冲突与释放", () =>
        {
            using var firstWindow = new HiddenWindow();
            using var secondWindow = new HiddenWindow();
            using var first = new HotkeyManager(firstWindow.Handle);
            using var second = new HotkeyManager(secondWindow.Handle);
            string? candidate = null;
            foreach (var name in new[] { "F23", "F22", "F21", "F20" })
                if (first.TryChange("Ctrl+Alt+Shift+" + name, _ => { }, out _)) { candidate = "Ctrl+Alt+Shift+" + name; break; }
            Check(candidate != null, "没有可用的测试快捷键");
            Check(!second.TryChange(candidate!, _ => { }, out _));
            first.Dispose();
            Check(second.TryChange(candidate!, _ => { }, out _));
        });
        Run("托盘菜单勾选文本不重复、通知与覆盖管理器可正常释放", () =>
        {
            using var tray = new TrayManager();
            tray.SetAutoStartupChecked(true);
            tray.SetAutoStartupChecked(false);
            using var toast = new ToastForm("测试标题", "测试消息", ToastType.Warning);
            Check(toast.AutoScaleMode == AutoScaleMode.Dpi && toast.Controls.Count == 4);
            using var target = new TestForm();
            target.Show();
            Application.DoEvents();
            var borders = new BorderOverlayManager();
            try
            {
                Check(borders.AddBorder(target.Handle) && borders.IsBorderVisible(target.Handle));
                target.Hide();
                borders.UpdatePosition(target.Handle);
                Check(borders.HasBorder(target.Handle) && !borders.IsBorderVisible(target.Handle));
            }
            finally { borders.RemoveAll(); }
        });
        if (args.Contains("--visual")) Run("Direct2D 实际像素与移动后绘制检查", TestRenderedPixels);
        Console.WriteLine($"结果：{_passed} 组通过，{_failed} 组失败。");
        if (User32.IsWindow(previousForeground)) User32.SetForegroundWindow(previousForeground);
        return _failed == 0 ? 0 : 1;
    }

    private static void TestOverlay()
    {
        // 测试窗口位于屏幕外；原生置顶验证需要前台权限，结束后恢复先前的前台窗口。
        using var target = new TestForm();
        using var other = new TestForm();
        target.Show();
        Application.DoEvents();
        var manager = new TopMostManager();
        try
        {
            var result = Await(manager.PinAsync(target.Handle)); Check(result.Success, result.Error);
            using var overlay = BorderOverlayWindow.Create(target.Handle);
            Check(overlay.Visible);
            var styles = User32.GetWindowLongPtrW(overlay.Handle, User32.GWL_EXSTYLE).ToInt64();
            Check((styles & (long)ExtendedWindowStyles.WS_EX_LAYERED) != 0);
            Check((styles & (long)ExtendedWindowStyles.WS_EX_TRANSPARENT) != 0);
            other.TopMost = true;
            other.Show();
            overlay.FollowTarget();
            Check(User32.GetWindow(overlay.Handle, 3) == target.Handle);
            Check(IsAboveInZOrder(other.Handle, target.Handle), "边框不能越过目标或其他置顶窗口");
            Check(IsAboveInZOrder(target.Handle, overlay.Handle), "边框不能越过目标窗口");
            target.Hide();
            overlay.FollowTarget();
            Check(!overlay.Visible && manager.IsPinned(target.Handle));
            target.Show();
            overlay.FollowTarget();
            Check(overlay.Visible && manager.IsStillTopMost(target.Handle));
            target.WindowState = FormWindowState.Minimized;
            overlay.FollowTarget();
            Check(!overlay.Visible);
            target.WindowState = FormWindowState.Normal;
            overlay.FollowTarget();
            Check(overlay.Visible);
        }
        finally { manager.ClearAll(); }
    }

    private static bool IsAboveInZOrder(IntPtr upper, IntPtr lower)
    {
        var current = User32.GetWindow(upper, 2); // GW_HWNDNEXT
        for (int i = 0; i < 4096 && current != IntPtr.Zero; i++)
        {
            if (current == lower) return true;
            current = User32.GetWindow(current, 2);
        }
        return false;
    }

    private sealed class TestForm : Form
    {
        public TestForm()
        { ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; Bounds = new Rectangle(-30000, -30000, 200, 100); }
        protected override bool ShowWithoutActivation => false;
    }

    private static void TestLiveMovement()
    {
        using var target = new TestForm();
        target.Show();
        Application.DoEvents();
        var manager = new TopMostManager();
        try
        {
            var result = Await(manager.PinAsync(target.Handle));
            Check(result.Success, result.Error);
            using var overlay = BorderOverlayWindow.Create(target.Handle);
            int renders = overlay.RenderCount;
            var initial = overlay.Bounds;
            var location = target.Location;
            for (int step = 1; step <= 120; step++)
            {
                target.Location = new Point(location.X + step * 3, location.Y + step * 2);
                overlay.FollowTarget(livePosition: true);
                Check(overlay.Left == initial.Left + step * 3 && overlay.Top == initial.Top + step * 2,
                    "不等待低频定时器即可跟随当前窗口位置");
                Check(overlay.RenderCount == renders, "纯移动不能重复呈现 Direct2D 帧");
            }
            target.Size += new Size(60, 40);
            overlay.FollowTarget(livePosition: true);
            Check(overlay.Size == initial.Size + new Size(60, 40));
            Check(overlay.RenderCount > renders, "尺寸改变时必须重新呈现 Direct2D 帧");
            overlay.FollowTarget();
        }
        finally { manager.ClearAll(); }
    }

    private static void TestRenderedPixels()
    {
        using var target = new TestForm();
        target.FormBorderStyle = FormBorderStyle.None;
        target.BackColor = Color.FromArgb(32, 35, 44);
        var area = Screen.PrimaryScreen!.WorkingArea;
        target.Bounds = new Rectangle(area.Left + 120, area.Top + 120, 400, 220);
        target.Controls.Add(new Label
        {
            Text = "Direct2D 边框绘制验证", ForeColor = Color.White,
            AutoSize = true, Location = new Point(24, 24),
        });
        target.Show();
        Application.DoEvents();
        var manager = new TopMostManager();
        try
        {
            var result = Await(manager.PinAsync(target.Handle));
            Check(result.Success, result.Error);
            using var overlay = BorderOverlayWindow.Create(target.Handle);
            using var strip = new Bitmap(408 * 3, 228);
            using var graphics = Graphics.FromImage(strip);
            for (int frame = 0; frame < 3; frame++)
            {
                if (frame > 0) target.Location += new Size(40, 25);
                overlay.FollowTarget();
                Application.DoEvents();
                DwmApi.DwmFlush();
                using var capture = new Bitmap(overlay.Bounds.Width, overlay.Bounds.Height);
                using (var screen = Graphics.FromImage(capture))
                    screen.CopyFromScreen(overlay.Bounds.Location, Point.Empty, capture.Size);
                var blue = capture.GetPixel(1, capture.Height / 2);
                Check(blue.B > 150 && blue.G > 60 && blue.R < 40,
                    $"边框实际像素不是蓝色：{blue}");
                var center = capture.GetPixel(capture.Width / 2, capture.Height / 2);
                Check(Math.Abs(center.R - target.BackColor.R) < 5 && Math.Abs(center.B - target.BackColor.B) < 5,
                    "边框不应遮挡目标窗口内容");
                graphics.DrawImageUnscaled(capture, frame * 408, 0);
            }
            string output = Path.Combine(Environment.CurrentDirectory, "publish", "direct2d-preview.png");
            Directory.CreateDirectory(Path.GetDirectoryName(output)!);
            strip.Save(output, System.Drawing.Imaging.ImageFormat.Png);
            Console.WriteLine("绘制截图：" + output);
        }
        finally { manager.ClearAll(); }
    }

    private static Hotkey Parse(string text)
    { Check(Hotkey.TryParse(text, out var result)); return result; }
    private static T Await<T>(Task<T> task)
    {
        var timeout = System.Diagnostics.Stopwatch.StartNew();
        while (!task.IsCompleted)
        {
            if (timeout.Elapsed > TimeSpan.FromSeconds(5)) throw new TimeoutException("异步操作未完成");
            Application.DoEvents();
            Thread.Sleep(5);
        }
        return task.GetAwaiter().GetResult();
    }
    private static void Check(bool condition, string? message = null)
    { if (!condition) throw new Exception(message ?? "断言失败"); }
    private static void Run(string name, Action test)
    {
        try { test(); _passed++; Console.WriteLine("PASS " + name); }
        catch (Exception ex) { _failed++; Console.WriteLine("FAIL " + name + ": " + ex); }
    }
    private static void WithDirectory(Action<string> test)
    {
        string root = Path.Combine(Path.GetTempPath(), "WindowTopMost.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try { test(root); }
        finally { Directory.Delete(root, true); }
    }

    private sealed class FakeHotkeys : IHotkeyApi
    {
        public Dictionary<int, Hotkey> Keys { get; } = new();
        public bool FailNext;
        public bool Register(IntPtr hwnd, int id, Hotkey hotkey, out int error)
        {
            error = FailNext ? 1409 : 0;
            if (FailNext) { FailNext = false; return false; }
            Keys.Add(id, hotkey);
            return true;
        }
        public bool Unregister(IntPtr hwnd, int id) => Keys.Remove(id);
    }

    private sealed class FakeWindows : IWindowApi
    {
        public WindowIdentity? Identity = new(1, 2);
        public bool TopMost, Fail, Ignore;
        public int Calls;
        public WindowIdentity? GetIdentity(IntPtr hwnd) => Identity;
        public bool IsTopMost(IntPtr hwnd) => TopMost;
        public string GetTitle(IntPtr hwnd) => "test";
        public bool SetTopMost(IntPtr hwnd, bool value, out int error)
        {
            Calls++;
            error = Fail ? 5 : 0;
            if (!Fail && !Ignore) TopMost = value;
            return !Fail;
        }
    }
}



