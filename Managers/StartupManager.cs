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
    /// 检查开机启动是否已启用（快捷方式是否存在）。
    /// </summary>
    public bool IsEnabled()
    {
        return File.Exists(ShortcutPath);
    }

    /// <summary>
    /// 启用开机启动：在启动文件夹创建快捷方式。
    /// </summary>
    public void Enable()
    {
        if (IsEnabled())
            return;

        try
        {
            CreateShortcut(ShortcutPath, Environment.ProcessPath,
                AppDomain.CurrentDomain.BaseDirectory, "WindowTopMost - 窗口置顶工具");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to enable startup: {ex.Message}");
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
            System.Diagnostics.Debug.WriteLine($"Failed to disable startup: {ex.Message}");
        }
    }

    /// <summary>
    /// 通过 WScript.Shell COM 创建快捷方式。
    /// </summary>
    private static void CreateShortcut(string shortcutPath, string? targetPath,
        string? workingDirectory, string? description)
    {
        if (targetPath == null)
            return;

        // 使用 WScript.Shell COM 创建快捷方式
        Type? shellType = null;
        object? shell = null;
        object? shortcut = null;

        try
        {
            shellType = Type.GetTypeFromProgID("WScript.Shell")
                ?? throw new InvalidOperationException("无法创建 WScript.Shell 实例");

            shell = Activator.CreateInstance(shellType);

            // 调用 CreateShortcut 方法
            shortcut = shellType.InvokeMember("CreateShortcut",
                System.Reflection.BindingFlags.InvokeMethod,
                null, shell, new object[] { shortcutPath });

            if (shortcut == null)
                throw new InvalidOperationException("CreateShortcut 返回 null");

            var shortcutType = shortcut.GetType();

            // 设置 TargetPath
            shortcutType.InvokeMember("TargetPath",
                System.Reflection.BindingFlags.SetProperty,
                null, shortcut, new object?[] { targetPath });

            // 设置 WorkingDirectory
            if (workingDirectory != null)
            {
                shortcutType.InvokeMember("WorkingDirectory",
                    System.Reflection.BindingFlags.SetProperty,
                    null, shortcut, new object?[] { workingDirectory });
            }

            // 设置 Description
            if (description != null)
            {
                shortcutType.InvokeMember("Description",
                    System.Reflection.BindingFlags.SetProperty,
                    null, shortcut, new object?[] { description });
            }

            // 保存
            shortcutType.InvokeMember("Save",
                System.Reflection.BindingFlags.InvokeMethod,
                null, shortcut, Array.Empty<object>());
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
