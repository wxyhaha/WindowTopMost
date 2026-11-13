# WindowTopMost

轻量级 Windows 窗口置顶工具，使用 C#、.NET 8、WinForms 和 Win32 API。

## 功能

- 默认按 `Ctrl + Alt + T` 切换当前窗口置顶；长按不会重复切换。
- 支持多个置顶窗口，显示 4 个物理像素宽的蓝色边框；最大化时改为内嵌边框，避免隐没在屏外或溢出邻屏。
- 边框采用分层窗口，鼠标穿透；随窗口移动、缩放和恢复同步。
- 隐藏、最小化时隐藏边框并保留记录，窗口销毁时清理记录。
- 取消、取消全部或正常退出时恢复接管前的置顶状态。原本就置顶的窗口仍保持置顶。
- 托盘菜单支持修改快捷键、开机启动、取消全部与退出。
- 新版采用单实例运行；更换旧版时应先退出旧实例。

## 下载与运行

从 [Releases](https://github.com/wxyhaha/WindowTopMost/releases) 下载已发布版本。自行编译本仓库可获得尚未发布的修改。

自包含发布包无需另外安装 .NET。当前发布目标为 Windows x64。

## 构建、测试与发布

需要 Windows 和 [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) 或更新 SDK：

```powershell
git clone https://github.com/wxyhaha/WindowTopMost.git
cd WindowTopMost

# 开发构建：运行时需要 .NET 8 Desktop Runtime
dotnet build -c Debug
# bin/Debug/net8.0-windows/WindowTopMost.exe

# 回归测试（包含短暂激活测试窗口的原生验证）
dotnet run --project tests/WindowTopMost.Tests -c Release

# 单文件自包含发布
dotnet publish WindowTopMost.csproj -c Release -o publish
# publish/WindowTopMost.exe
```

Release 配置启用 `win-x64` 和自包含运行时。`dotnet build -c Release` 的输出在 `bin/Release/net8.0-windows/win-x64/`，是多文件构建；需要单文件时使用 `dotnet publish`。发布包包含运行时，实际体积取决于 SDK/运行时版本。

## 快捷键与配置

右键托盘图标选择“修改快捷键”，点击输入框录入组合键，再点击保存。新组合发生冲突或配置保存失败时，原快捷键保留。Windows 保留的组合键可能无法注册或录入。

配置保存在 `%LOCALAPPDATA%\WindowTopMost\config.json`：

```json
{
  "hotkey": "Ctrl+Alt+T",
  "autoStartup": false
}
```

兼容旧版 PascalCase 属性名。首次加载时，如用户目录没有配置，会读取并迁移程序目录中的旧 `config.json`，保留旧文件。损坏配置不会被自动覆盖，会使用默认设置并给出提示。

开机启动通过当前用户 Startup 文件夹的快捷方式控制，托盘勾选以快捷方式存在且指向当前程序为准。手动编辑 `autoStartup` 不会修改系统启动项。移动程序后，重新开启开机启动即可更新快捷方式路径。

## 运行与诊断

- 位置更新以 WinEvent 事件为主，存在置顶记录时每 300ms 兜底检查；无置顶记录时停止定时器。
- 拖动时立即按实时窗口矩形跟随，并启用 16ms 的短时补偿；静止后自动停止高频补偿。纯移动复用已有边框，不重建绘图区域；拖动结束重新校准可见边距。系统调度和桌面合成仍可能带来帧间差异。
- 实际置顶状态验证成功后才显示成功通知；失败显示提示，并记录日志。
- 跨线程置顶请求采用异步方式，避免无响应窗口阻塞托盘；暂未确认的请求保留记录，可取消或稍后重试。
- 日志位于 `%LOCALAPPDATA%\WindowTopMost\app.log`，超过 1MiB 时滚动保留一个旧文件。
- 某些窗口可能拒绝状态修改；程序不会自动提权。
- 正常退出会尝试还原窗口；强制结束进程或系统崩溃无法保证执行清理。

详细回归范围和人工检查清单见 [验证说明](docs/TESTING.md)。CPU 与内存占用需按实际环境测量。

## 结构

- `Program.cs`：单实例、启动、异常记录。
- `AppContext.cs`：UI 线程事件协调、窗口生命周期与清理。
- `Hotkey.cs`：快捷键解析、格式化和校验。
- `Managers/`：置顶、快捷键、配置、边框、托盘、通知和开机启动。
- `Forms/`：消息窗口、快捷键设置、边框与通知。
- `NativeMethods/`：Win32 声明。
- `tests/WindowTopMost.Tests/`：自动回归测试。

## License

[MIT](LICENSE)
