namespace WindowTopMost;

/// <summary>
/// 应用程序入口。
/// 启动后台常驻程序，无主窗口，驻留系统托盘。
/// </summary>
static class Program
{
    [STAThread]
    static void Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);

        try
        {
            Application.Run(new AppContext());
        }
        catch (Exception ex)
        {
            // 未捕获的异常记录到事件日志
            System.Diagnostics.Debug.WriteLine($"Fatal error: {ex}");
            // 重启前清理
        }
    }
}
