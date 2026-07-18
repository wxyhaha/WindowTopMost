# WindowTopMost

> 轻量级 Windows 窗口置顶工具 · 替代 PowerToys Always On Top

一个极简的 Windows 常驻后台工具，**唯一功能**就是置顶/取消置顶任意窗口——完全替代 Microsoft PowerToys 的 Always On Top 功能，没有多余功能。

## 特点

- 🪟 **Windows 原生** — C# + Win32 API，无 Electron/WPF 等框架
- ⚡ **极致轻量** — Release 仅 44KB（不含运行时），CPU ≈ 0%，内存 < 10MB
- 🎯 **一键切换** — `Ctrl + Alt + T` 全局快捷键
- 📌 **多窗口置顶** — 允许多个窗口同时保持置顶，互不影响
- 🔵 **蓝色边框** — 置顶窗口外侧显示 4px 蓝色边框，鼠标穿透，不拦截操作
- 🔄 **实时跟随** — 边框随窗口移动/缩放/最大化实时同步
- 🧹 **自动清理** — 窗口关闭后自动移除边框和记录
- ⚙️ **快捷键可修改** — 支持 Ctrl/Alt/Shift/Win + 任意键
- 🔛 **可选开机启动** — 使用 Startup 文件夹，无需管理员权限

## 截图

```
  ┌──────────────────────────────────┐
  │  ┌──┐                            │
  │  │📌│  窗口置顶工具已在后台运行   │
  │  └──┘  按 Ctrl+Alt+T 切换置顶     │
  │                                  │
  │         ┌───────────────┐        │
  │         │ 托盘图标右键  │        │
  │         │ 修改快捷键    │        │
  │         │ 开机启动 ✓    │        │
  │         │ 取消所有置顶  │        │
  │         │ 退出          │        │
  │         └───────────────┘        │
  └──────────────────────────────────┘
```

## 使用方式

### 直接下载（推荐）

从 [Releases](https://github.com/USER/WindowTopMost/releases) 下载最新版 `WindowTopMost.exe`，双击运行即可。

> 单文件自包含，**无需安装 .NET 运行时**。

### 自行编译

需要 [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)：

```bash
git clone https://github.com/USER/WindowTopMost.git
cd WindowTopMost

# 方式一：快速构建（需要本机安装 .NET 8 运行时才能运行）
dotnet build -c Release
# 输出在 bin/Release/net8.0-windows/WindowTopMost.exe

# 方式二：发布为单文件自包含（无需运行时，双击即用，推荐分发）
dotnet publish -c Release -o publish
# 输出在 publish/WindowTopMost.exe（约 69MB）
```

> ⚠️ `dotnet build` 产生的 exe 需要本机安装 .NET 8 运行时。
> **给其他人直接使用**请用 `dotnet publish` 产出的 `publish/WindowTopMost.exe`。

## 快捷键

| 操作 | 默认快捷键 |
|------|-----------|
| 切换置顶 | `Ctrl + Alt + T` |
| 修改快捷键 | 右键托盘 → 修改快捷键 |
| 取消所有置顶 | 右键托盘 → 取消所有置顶 |

## 配置

程序目录下的 `config.json`：

```json
{
  "hotkey": "Ctrl+Alt+T",
  "autoStartup": false
}
```

可通过托盘菜单修改，重启后自动加载。

## 技术栈

| 技术 | 用途 |
|------|------|
| C# / .NET 8 | 主开发语言和框架 |
| WinForms | 托盘图标和设置窗口 |
| Win32 API (P/Invoke) | 全局快捷键、窗口置顶、事件钩子、边框 Overlay |
| `SetWinEventHook` | 窗口移动/缩放/关闭事件跟踪（零轮询） |
| `DwmGetWindowAttribute` | 获取窗口精确可见区域 |
| `RegisterHotKey` | 全局快捷键 |

## 项目结构

```
WindowTopMost/
├── Program.cs                  # 入口
├── AppContext.cs               # 应用上下文，组合所有模块
├── Config.cs                   # 配置模型
├── NativeMethods/
│   └── NativeMethods.cs        # Win32 API 声明
├── Managers/
│   ├── TopMostManager.cs       # 置顶逻辑
│   ├── HotkeyManager.cs        # 全局快捷键
│   ├── BorderOverlayManager.cs # 蓝色边框管理
│   ├── TrayManager.cs          # 系统托盘
│   ├── ToastManager.cs         # Toast 通知
│   ├── StartupManager.cs       # 开机启动
│   ├── ConfigManager.cs        # 配置读写
│   └── IconHelper.cs           # 图标生成
└── Forms/
    ├── HiddenWindow.cs         # 隐藏消息窗口
    ├── BorderOverlayForm.cs    # 边框 Overlay
    ├── HotkeySettingForm.cs    # 快捷键设置
    └── ToastForm.cs            # Toast 弹窗
```

## License

MIT
