namespace WindowTopMost;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var instance = new Mutex(true, @"Local\WindowTopMost.SingleInstance", out bool first);
        if (!first) return;
        try
        {
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            AppDomain.CurrentDomain.UnhandledException += (_, args) =>
                AppLog.Write("未处理异常", args.ExceptionObject as Exception);
            using var context = new AppContext();
            Application.Run(context);
        }
        catch (Exception ex)
        {
            AppLog.Write("程序运行失败", ex);
            MessageBox.Show("程序运行失败，详情已写入用户目录中的 WindowTopMost\\app.log。",
                "WindowTopMost", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally { instance.ReleaseMutex(); }
    }
}
