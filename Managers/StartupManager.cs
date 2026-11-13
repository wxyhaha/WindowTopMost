using System.Runtime.InteropServices;

namespace WindowTopMost.Managers;

/// <summary>
/// 开机启动管理器。
/// 使用 Windows 启动文件夹创建/删除快捷方式，无需管理员权限。
/// 使用 WScript.Shell COM 接口创建 .lnk 文件。
/// </summary>
internal class StartupManager
{
    private const string ShortcutName = "WindowTopMost.lnk";

    /// <summary>
    /// 启动文件夹路径。
    /// </summary>
    private static string StartupFolder =>
        Environment.GetFolderPath(Environment.SpecialFolder.Startup);

    /// <summary>
    /// 快捷方式完整路径。
    /// </summary>
    private static string ShortcutPath =>
        Path.Combine(StartupFolder, ShortcutName);

    /// <summary>
    /// 检查开机启动是否已启用（快捷方式存在且指向当前程序路径）。
    /// </summary>
    public bool IsEnabled()
    {
        if (!File.Exists(ShortcutPath)) return false;
        string? currentPath = Environment.ProcessPath;
        if (string.IsNullOrEmpty(currentPath)) return true;
        try
        {
            string? targetPath = ReadShortcutTarget(ShortcutPath);
            return string.IsNullOrEmpty(targetPath) ||
                string.Equals(Path.GetFullPath(targetPath), Path.GetFullPath(currentPath), StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            // WScript.Shell 不可用或快捷方式读取异常时退化为文件存在性检查
            return true;
        }
    }

    /// <summary>
    /// 启用开机启动：在启动文件夹创建快捷方式。
    /// </summary>
    public void Enable()
    {
        try
        {
            CreateShortcut(ShortcutPath, Environment.ProcessPath,
                AppDomain.CurrentDomain.BaseDirectory, "WindowTopMost - 窗口置顶工具");
        }
        catch (Exception ex)
        {
            AppLog.Write("启用开机启动失败", ex);
            throw;
        }
    }

    /// <summary>
    /// 禁用开机启动：删除启动文件夹中的快捷方式。
    /// </summary>
    public void Disable()
    {
        try
        {
            if (File.Exists(ShortcutPath))
                File.Delete(ShortcutPath);
        }
        catch (Exception ex)
        {
            AppLog.Write("禁用开机启动失败", ex);
            throw;
        }
    }

    private static string? ReadShortcutTarget(string shortcutPath) =>
        WithWshShortcut(shortcutPath, (shortcut, type) =>
            type.InvokeMember("TargetPath", System.Reflection.BindingFlags.GetProperty,
                null, shortcut, null) as string);

    /// <summary>
    /// 通过 WScript.Shell COM 创建快捷方式。
    /// </summary>
    private static void CreateShortcut(string shortcutPath, string? targetPath,
        string? workingDirectory, string? description)
    {
        if (targetPath == null)
            throw new InvalidOperationException("无法确定程序路径");

        WithWshShortcut<object?>(shortcutPath, (shortcut, shortcutType) =>
        {
            shortcutType.InvokeMember("TargetPath",
                System.Reflection.BindingFlags.SetProperty,
                null, shortcut, new object?[] { targetPath });

            if (workingDirectory != null)
            {
                shortcutType.InvokeMember("WorkingDirectory",
                    System.Reflection.BindingFlags.SetProperty,
                    null, shortcut, new object?[] { workingDirectory });
            }

            if (description != null)
            {
                shortcutType.InvokeMember("Description",
                    System.Reflection.BindingFlags.SetProperty,
                    null, shortcut, new object?[] { description });
            }

            shortcutType.InvokeMember("Save",
                System.Reflection.BindingFlags.InvokeMethod,
                null, shortcut, Array.Empty<object>());
            return null;
        });
    }

    private static T WithWshShortcut<T>(string shortcutPath, Func<object, Type, T> action)
    {
        object? shell = null;
        object? shortcut = null;
        try
        {
            var shellType = Type.GetTypeFromProgID("WScript.Shell")
                ?? throw new InvalidOperationException("无法创建 WScript.Shell 实例");

            shell = Activator.CreateInstance(shellType);
            shortcut = shellType.InvokeMember("CreateShortcut",
                System.Reflection.BindingFlags.InvokeMethod,
                null, shell, new object[] { shortcutPath })
                ?? throw new InvalidOperationException("CreateShortcut 返回 null");

            return action(shortcut, shortcut.GetType());
        }
        finally
        {
            if (shortcut != null && Marshal.IsComObject(shortcut))
                Marshal.ReleaseComObject(shortcut);
            if (shell != null && Marshal.IsComObject(shell))
                Marshal.ReleaseComObject(shell);
        }
    }
}
