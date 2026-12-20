# DesktopZones

> 不改变文件真实位置的 Windows 桌面分区与图标布局助手。

DesktopZones 通过保留 Windows 原生桌面图标，在桌面上绘制分区浮层，并自动整理图标位置，帮助用户把桌面划分为“工作”“常用软件”“临时文件”等清晰区域。

## 项目状态

当前处于 **方案设计与 P0 技术验证阶段**，尚未发布可运行版本。

- [x] 产品与技术设计方案
- [x] 项目仓库初始化
- [ ] .NET 8 开发环境
- [ ] Shell 桌面图标技术验证
- [ ] 桌面浮层技术验证
- [ ] MVP 实现

完整方案见：[docs/设计方案.md](docs/设计方案.md)

## 核心原则

- 默认只调整图标显示位置，不移动真实文件
- 保留 Windows 原生双击、右键、拖拽和快捷方式体验
- 手动操作优先，自动分类仅作为建议
- 所有整理操作都可撤销、可恢复
- 从架构上支持多显示器和 Per-Monitor DPI

## 技术栈

- C# / .NET 8
- WPF
- Windows Shell API（`IFolderView` / `IFolderView2`）
- 本地 JSON 配置

## 计划中的模块

| 模块 | 职责 |
|---|---|
| `DesktopZones.App` | WPF 界面、托盘、快捷键、单实例 |
| `DesktopZones.Core` | 区域、图标、布局、快照等领域模型 |
| `DesktopZones.Shell` | Windows 桌面视图与图标位置接口 |
| `DesktopZones.Desktop` | 桌面浮层、鼠标穿透、DPI 与显示器坐标 |
| `DesktopZones.Infrastructure` | 配置、日志、启动项、版本迁移 |
| `DesktopZones.ShellProbe` | P0 阶段桌面 Shell 技术验证工具 |

## 开发环境

- Windows 10 22H2 / Windows 11
- .NET 8 SDK
- Visual Studio 2022 或 JetBrains Rider（可选）

## 快速开始

```powershell
dotnet build DesktopZones.sln
```

> 项目骨架将在 P0 阶段逐步补齐。