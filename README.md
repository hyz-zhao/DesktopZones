# DesktopZones

> 不改变文件真实位置的 Windows 桌面分区与图标布局助手。

DesktopZones 在 Windows 桌面上显示可滚动的收纳框，把桌面文件夹、快捷方式和文件的打开入口分为“工作”“常用软件”“临时文件”等区域。默认不移动原始图标或文件。

## 项目状态

当前提供 **0.7.0 桌面收纳测试版**：可在资源管理器中定位框内的原文件，并将布局导出为 JSON，导入前确认并备份。保留跨框拖动、自动刷新、副屏临时停靠与桌面恢复。本版不隐藏原桌面图标。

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
- [x] 0.3 滚动收纳框：小尺寸、滚动条、图标打开、桌面拖动缩放及旧配置升级
- [x] 0.4 托盘常驻、桌面文件拖入归区、右键移出及自动保存
- [x] 0.4.1 区域内容页、搜索选择器、跨筛选勾选、来源与转区提示、自动保存及撤销
- [x] 0.4.2 框内拖动排序、边缘滚动、管理页上移／下移及保存撤销
- [x] 0.5.0 跨框拖动、自动刷新、确认重命名后保留归属
- [x] 0.6.0 临时停靠、桌面宿主恢复、唤醒后重新检测（隔离场景已验证）
- [x] 0.7.0 打开所在位置、布局导出／导入与导入前备份
- [ ] 原桌面图标去重与可恢复验证
- [ ] MVP 完整验收

完整方案见：[docs/设计方案.md](docs/设计方案.md)

## 试用 0.7.0 桌面收纳测试版

先保存并退出旧版本。打开 `artifacts/DesktopZones-0.7.0-test-win-x64/`，双击 **DesktopZones.App.exe**。发布目录包含运行时，请保留整个目录。

- 每个框默认约 **360 × 280**，内容超出首屏时用鼠标滚轮或滚动条浏览。
- 拖动标题移动，拖动右下角手柄缩放；拖动结束保存尺寸和位置，锁定后不能移动或缩放。
- 副屏离线时，标为「临时」的框会在主屏显示，仍可使用图标，但不调整框的位置和大小。原屏以相同系统显示器编号重连后回到原位，临时排布不写盘。
- 把框内图标拖到另一个框的图标区，高亮后松手即可转移归属。目标是手动顺序时可按插入线定位；按名称或类型排序时保留目标排序方式。按 Esc 或在接收区外松手可取消。
- 设置为「手动顺序」后，在同一框内拖动图标可改序。拖到图标区上下边缘可滚动；也可在「区域内容」选中一项后上移／下移。
- 新增桌面图标默认未分组；可确认的重命名保留归属，删除的项目保留失效占位。自动扫描失败时保留上次结果，仍可点「重新扫描桌面」。
- 在管理窗口「选区域 → ＋ 添加图标 → 搜索或筛选 → 勾选 → 添加到此区域」，确认后自动保存。不用按 Ctrl；切换筛选时保留勾选。
- 「区域内容」中可直接打开、移出入口，「布局预览」单独切换。添加、移出或调整顺序后可点击「撤销编辑」，撤销也会保存。
- 框内右键「打开所在位置」，或在管理页点「所在位置」，可在资源管理器中选中原项目；快捷方式定位到其自身。
- 顶部「导出布局／导入布局」可备份和还原区域、图标归属与顺序。导入是替换，不是合并；导出可能包含本机图标路径，请勿公开分享。
- 也可以把桌面上的文件夹、快捷方式或文件拖进框，归属自动保存；框内双击或按 Enter 打开，右键可移出。
- 点击管理窗口右上角 × 只隐藏管理窗口。通知区域（可能在 ^ 内）的托盘菜单可重开管理窗口、显示／隐藏收纳框或彻底退出。
- 框内是原文件/快捷方式的打开入口，**原桌面图标保留**，不移动或隐藏真实文件。
- 旧版大框首次读取时收紧，保留归属和主题；也可点击“缩为小框”。用户之后调整的大小会保留。
- `Start-Demo.cmd` 使用隔离的模拟图标演示，不接收真实桌面图标；测试真实拖放请启动主程序。

详细步骤、升级行为和当前边界见 [测试版使用说明](docs/测试版使用说明.md)。

```powershell
dotnet run --project src/DesktopZones.App
dotnet run --project src/DesktopZones.App -- --demo
.\scripts\Publish-Preview.ps1
```
## 核心原则

- 默认只记录图标归属，不移动真实文件或原始图标位置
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

已用实际 WPF 窗口、模拟系统事件验证恢复路径；真实 Explorer 重启、物理拔插与睡眠见[验收清单](docs/真实环境验收.md)。原图标按项隐藏尚未找到可安全恢复的方案，详见[去重验证](docs/原桌面图标去重验证.md)。可选开机启动待后续加入。
