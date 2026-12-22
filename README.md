# DesktopZones

> 不改变文件真实位置的 Windows 桌面分区与图标布局助手。

DesktopZones 通过保留 Windows 原生桌面图标，在桌面上绘制分区浮层，并自动整理图标位置，帮助用户把桌面划分为“工作”“常用软件”“临时文件”等清晰区域。

## 项目状态

当前处于 **P0 技术验证阶段**。桌面图标只读扫描、快照存储、安全移动计划、只读预演、桌面浮层 P0 基础层，以及区域模型、图标归属对账和确定性网格布局引擎已经实现；真实 Explorer 重启恢复和更多显示/DPI 环境仍待受控验证，已提供 0.2.0 桌面整理测试版：区域编辑、图标分配、网格预览、本地配置、撤销与可选桌面背景。0.2.0 新增“应用到桌面”和“恢复原位置”，已完成一个已分配图标的真实移动与恢复验证。

- [x] 产品与技术设计方案
- [x] 项目仓库初始化
- [x] .NET 8 开发环境
- [x] Shell 桌面图标只读扫描
- [x] 图标移动计划、位置校验与恢复预演
- [x] 带版本号的 JSON 快照存储
- [x] 桌面浮层 P0 基础层：多显示器、Per-Monitor DPI、鼠标穿透与编辑模式；0.1.1 默认兼容标记层，修复壁纸层遮挡
- [x] 区域模型、图标归属对账与确定性网格布局引擎
- [x] 区域配置 JSON 存储、原子更新、单份备份与版本校验（尚无跨版本迁移链）
- [x] 0.1 安全预览 UI：区域编辑、拖动缩放、归属分配、搜索、排序、撤销、背景开关与单实例
- [x] 一个已分配图标的真实位置写入、校验及恢复验证（全部 160 个图标恢复后一致）
- [ ] 真实 Explorer 重启与 Shell/WPF 坐标精确对应验证
- [ ] MVP 实现

完整方案见：[docs/设计方案.md](docs/设计方案.md)

## 试用 0.2.0 桌面整理测试版

发布目录：`artifacts/DesktopZones-0.2.0-test-win-x64/`。双击目录中的 **DesktopZones.App.exe** 即可测试；目录包含 .NET 8 运行时，无需额外安装。请保留整个目录，不要单独拷贝 EXE。

- 首次只读扫描真实桌面，并创建两个未分配图标的示例区域。
- 支持管理窗口内拖动 / 缩放区域、编辑样式、分配图标、手动排序、搜索、容量诊断与撤销。
- 点击“保存配置”，重启后恢复；可选显示鼠标穿透的桌面分区背景，关闭窗口即移除。
- 分配后点击“应用到桌面”，确认后把真实图标排进区域；操作前保存原位置，可点击“恢复原位置”撤销。
- `Start-Demo.cmd` 使用 12 个模拟图标，配置与真实模式隔离。

0.1.1 修复了“开启背景但桌面没有标记”的问题：默认使用非置顶、鼠标穿透的兼容层，边框与标题显示在原生图标上方，底色最多 8%。已经保存的 0.1 配置可直接读取。

详细步骤和数据位置见：[测试版使用说明](docs/测试版使用说明.md)。

从源码启动 / 发布：

```powershell
dotnet run --project src/DesktopZones.App
# 不读取真实图标的演示模式
dotnet run --project src/DesktopZones.App -- --demo
# 发布包含运行时的 Windows x64 目录版
.\scripts\Publish-Preview.ps1
```

## 核心原则

- 默认只调整图标显示位置，不移动真实文件
- 保留 Windows 原生双击、右键、拖拽和快捷方式体验
- 手动操作优先，自动分类仅作为建议
- 所有整理操作都可撤销、可恢复
- 从架构上支持多显示器和 Per-Monitor DPI
- 写入操作必须显式开启，并在写入前保存完整快照

## 技术栈

- C# / .NET 8
- WPF
- Windows Shell API（`IFolderView` / `IFolderView2`）
- 本地 JSON 配置与快照

## 模块划分

| 模块 | 职责 |
|---|---|
| `DesktopZones.App` | WPF 界面、托盘、快捷键、单实例 |
| `DesktopZones.Core` | 图标身份、移动计划、位置校验、几何模型、区域归属与网格布局 |
| `DesktopZones.Shell` | 桌面视图扫描、安全位置写入与回滚 |
| `DesktopZones.Desktop` | 桌面浮层、鼠标穿透、DPI 与显示器坐标 |
| `DesktopZones.Infrastructure` | JSON 快照存储、配置、日志与后续启动项能力 |
| `DesktopZones.ShellProbe` | P0 阶段桌面 Shell 扫描与位置操作验证工具 |
| `DesktopZones.DesktopProbe` | 桌面显示器、DPI、宿主窗口与浮层烟雾测试工具 |

## 开发环境

- Windows 10 22H2 / Windows 11
- .NET 8 SDK
- Visual Studio 2022 或 JetBrains Rider（可选）

## ShellProbe 技术验证

`DesktopZones.ShellProbe` 通过 `IShellWindows -> IServiceProvider -> IShellBrowser -> IFolderView / IFolderView2` 读取桌面视图，并提供受控的位置操作预演与写入入口。

已支持：

- 读取桌面窗口句柄、图标数量、视图模式、图标间距与自动排列状态
- 读取图标序号、显示名、解析名、文件系统路径、Item ID、类型与坐标
- 保存带 Schema 版本和保存时间的 UTF-8 JSON 快照
- 按当前图标索引生成移动计划并执行只读预演
- 按已保存快照生成恢复计划并执行只读预演
- 写入前重新扫描、重新获取 PIDL 并核对稳定图标身份
- 写入后校验位置，失败时尝试整批回滚

### 安全约束

- 默认严格只读；`--move` 和 `--restore` 不带 `--allow-write` 时只做预演
- `--allow-write` 必须同时提供 `--save`
- 自动排列开启或状态未知时拒绝生成移动计划
- 不修改自动排列设置或 Folder Flags
- 只调整 Shell 图标显示位置，不移动、重命名或删除真实文件
- 当前尚未在真实桌面上执行 `--allow-write` 写入验证

### 使用示例

```powershell
# 查看帮助
dotnet run --project tools/DesktopZones.ShellProbe/DesktopZones.ShellProbe.csproj -- --help

# 输出可读桌面快照
dotnet run --project tools/DesktopZones.ShellProbe/DesktopZones.ShellProbe.csproj

# 输出 UTF-8 JSON，并保存完整快照
dotnet run --project tools/DesktopZones.ShellProbe/DesktopZones.ShellProbe.csproj -- --json --save .\desktop.json

# 只读移动预演：将索引 0 的图标移动到 (200, 300)，不会写入
dotnet run --project tools/DesktopZones.ShellProbe/DesktopZones.ShellProbe.csproj -- --move 0:200,300

# 只读恢复预演：不会写入
dotnet run --project tools/DesktopZones.ShellProbe/DesktopZones.ShellProbe.csproj -- --restore .\desktop.json
```

## DesktopProbe 技术验证

`DesktopZones.DesktopProbe` 用于验证桌面浮层所依赖的显示环境，不移动、选择或修改任何桌面图标和真实文件。

已支持：

- 枚举显示器物理边界、工作区、主屏标记和每显示器 DPI 缩放
- 读取负坐标显示器布局
- 定位 `Progman` / `WorkerW` 下的 `SHELLDLL_DefView`
- 生成壁纸 `WorkerW` 挂载计划与顶层降级计划
- 短暂显示每显示器一个鼠标穿透浮层，并输出窗口样式、父窗口和物理边界诊断
- 验证常态与编辑模式切换、恢复常态，以及布局未变化时不重建窗口

### 使用示例

```powershell
# 输出可读的显示器、DPI、桌面宿主和挂载计划
dotnet run --project tools/DesktopZones.DesktopProbe/DesktopZones.DesktopProbe.csproj

# 以 JSON 输出探测结果
dotnet run --project tools/DesktopZones.DesktopProbe/DesktopZones.DesktopProbe.csproj -- --json

# 显示 1 秒测试浮层，并验证编辑模式切换与恢复
dotnet run --project tools/DesktopZones.DesktopProbe/DesktopZones.DesktopProbe.csproj -- --smoke-layer --smoke-interactive --seconds 1
```

> 当前尚未执行真实 Explorer 重启验证，也未在真实桌面上执行 `ShellProbe --allow-write` 写入验证。

## 区域与布局核心

`DesktopZones.Core` 已实现不访问 Shell、也不移动真实文件的纯数据层：

- 区域以显示器为基准保存归一化位置，支持负坐标显示器、锁定和折叠预留
- 每个图标最多归属一个区域；支持调整区域、分配与移除图标、维护手动顺序
- 桌面快照对账：保留仍存在图标、移除已消失图标、新图标保持未分组、标记重复身份
- 网格布局：按行或按列排列，支持手动、名称、类型排序
- 使用当前 `DesktopSnapshot.Spacing` 对齐图标网格，并扣除标题栏、边框和内边距
- 容量不足时返回结构化溢出记录，不静默隐藏图标
- 对区域越界、工作区裁剪、内容区不足、图标缺失和身份歧义返回明确诊断
- 布局结果可转换为 `DesktopIconMoveRequest`，但仍不会直接执行写入

当前排序暂不包含修改时间，因为只读图标模型尚未采集该字段；待模型扩展后再加入。

## 快速开始

```powershell
dotnet build DesktopZones.sln
dotnet test DesktopZones.sln --no-build
```

下一步先收集桌面整理测试版的试用反馈，再完善交互、托盘常驻和配置迁移；真实位置写入、坐标精确对应、位置撤销和真实 Explorer 重启验证将在用户确认后分步完成。
