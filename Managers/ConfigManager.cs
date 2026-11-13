using System.Text.Json;

namespace WindowTopMost.Managers;

internal sealed class ConfigManager
{
    private readonly string _configPath;
    private readonly string _legacyPath;
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
    };
    public string? LoadWarning { get; private set; }

    public ConfigManager(string? configPath = null, string? legacyPath = null)
    {
        _configPath = configPath ?? Path.Combine(AppLog.DataDirectory, "config.json");
        _legacyPath = legacyPath ?? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.json");
    }

    public Config Load()
    {
        LoadWarning = null;
        string source = File.Exists(_configPath) ? _configPath : _legacyPath;
        if (!File.Exists(source)) return new Config();
        try
        {
            var config = JsonSerializer.Deserialize<Config>(File.ReadAllText(source), Options)
                ?? throw new InvalidDataException("配置为空");
            if (!Hotkey.TryParse(config.Hotkey, out var hotkey))
                throw new InvalidDataException("快捷键格式无效");
            config.Hotkey = hotkey.ToString();
            if (source != _configPath)
            {
                try { Save(config); }
                catch (Exception ex)
                { LoadWarning = "旧配置已读取，但迁移到用户目录失败。"; AppLog.Write(LoadWarning, ex); }
            }
            return config;
        }
        catch (Exception ex)
        {
            LoadWarning = "配置读取失败，已使用默认设置；原配置文件未改动。";
            AppLog.Write(LoadWarning, ex);
            return new Config();
        }
    }

    public void Save(Config config)
    {
        if (!Hotkey.TryParse(config.Hotkey, out _)) throw new InvalidDataException("快捷键格式无效");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_configPath))!);
        string temporary = _configPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, config, Options);
                stream.Flush(true);
            }
            File.Move(temporary, _configPath, true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}
