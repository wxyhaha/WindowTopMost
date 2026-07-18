using System.Text.Json;

namespace WindowTopMost.Managers;

/// <summary>
/// 配置文件管理。
/// 读写程序目录下的 config.json，使用 System.Text.Json 序列化。
/// </summary>
internal class ConfigManager
{
    private readonly string _configPath;

    public ConfigManager()
    {
        _configPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.json");
    }

    /// <summary>
    /// 默认配置（首次运行时使用）。
    /// </summary>
    private static Config DefaultConfig => new();

    /// <summary>
    /// 从 config.json 加载配置。文件不存在或格式错误时返回默认配置。
    /// </summary>
    public Config Load()
    {
        try
        {
            if (!File.Exists(_configPath))
                return DefaultConfig;

            var json = File.ReadAllText(_configPath);
            var config = JsonSerializer.Deserialize<Config>(json);
            return config ?? DefaultConfig;
        }
        catch
        {
            return DefaultConfig;
        }
    }

    /// <summary>
    /// 保存配置到 config.json。
    /// </summary>
    public void Save(Config config)
    {
        try
        {
            var json = JsonSerializer.Serialize(config, new JsonSerializerOptions
            {
                WriteIndented = true
            });
            File.WriteAllText(_configPath, json);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Save config failed: {ex.Message}");
        }
    }
}
