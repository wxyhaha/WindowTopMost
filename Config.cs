namespace WindowTopMost;

/// <summary>
/// 应用程序配置数据模型。
/// 对应 config.json 的结构，使用 System.Text.Json 序列化。
/// </summary>
internal class Config
{
    /// <summary>
    /// 全局快捷键组合，格式如 "Ctrl+Alt+T"。
    /// </summary>
    public string Hotkey { get; set; } = "Ctrl+Alt+T";

    /// <summary>
    /// 是否开机自启动。
    /// </summary>
    public bool AutoStartup { get; set; } = false;
}
