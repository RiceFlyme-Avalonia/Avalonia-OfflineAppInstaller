# Avalonia-OfflineAppInstaller 软件离线安装器

基于 **Avalonia UI 12 + .NET 10（C#）** 的本地软件批量静默安装工具，面向 **PE / 无网络 / 内网**环境：使用本地安装包或离线源清单完成批量部署，全程不联网下载。

> 当前版本：**v1.0.0**　|　目标框架：`net10.0-windows`　|　平台：Windows 10/11 x64

## 功能特性

- **本地安装包管理**：添加本地 `.exe/.msi` 等安装包，维护安装条目与静默参数。
- **离线源清单**：通过清单文件描述软件名称、安装包路径与静默参数，便于在 PE 或内网批量复用。
- **批量静默安装**：按顺序批量执行，支持常见安装包的静默参数（如 `/S`、`/quiet`、`/qn` 等，可按软件调整）。
- **右键菜单操作**：对条目进行编辑、删除、打开所在目录、单独安装等操作，工具栏保持精简。
- **运行库识别**：可识别/选择常见运行库与架构，便于在干净系统或 PE 中补齐依赖。
- **单实例唤醒**：重复启动时激活已有窗口。
- **PE 友好**：不依赖网络；在无 PowerShell 的 PE 中，相关调用会自动降级。

## 技术栈

- .NET 10（`net10.0-windows`）、C#、Avalonia UI 12.1.5
- 进程与安装包调用、JSON 清单持久化
- 单文件自包含发布（`PublishSingleFile` + 裁剪）

## 环境要求

- Windows 10 / 11（x64）；可在 Windows PE 中运行（需基础存储与进程支持）。
- 开发构建需安装 [.NET 10 SDK](https://dotnet.microsoft.com/download)。

## 构建

```powershell
dotnet restore
dotnet build -c Release
```

```powershell
dotnet publish -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true `
  -o publish
```

## 目录结构

```
Avalonia-OfflineAppInstaller/
├─ Assets/        # 图标等资源
├─ Core/          # 安装条目模型、清单读写、静默安装执行、运行库识别等
├─ Views/         # 主窗口与编辑/选择页面
├─ App.axaml(.cs)
├─ Program.cs
├─ app.manifest
├─ OfflineAppInstaller.csproj
└─ 发布.ps1
```

## 配置与数据

- `settings.json`：离线源条目等配置（默认空列表，首次运行可自动生成）。
- 安装包与清单请放在本地可访问目录；批量部署前建议先在测试机验证静默参数。

## 免责声明

- 本项目仅供学习与技术交流，按“现状”提供。
- 静默安装会修改系统、写入文件与注册表，请确认安装包来源可信、参数正确；因安装包本身或误操作导致的问题由使用者承担。
- 所安装软件的版权与许可归各自权利人所有，请遵守对应许可协议。


<!-- SCREENSHOTS:START -->
## 界面预览

![离线安装清单与右键菜单](docs/screenshots/01-main.png)

<!-- SCREENSHOTS:END -->

## 许可
本项目基于 [MIT License](LICENSE) 开源，版权所有 © 2026 RiceFlyme。

> 第三方组件（如 Avalonia 等 NuGet 依赖）遵循其各自许可证，具体以各依赖包内的 LICENSE 为准。
