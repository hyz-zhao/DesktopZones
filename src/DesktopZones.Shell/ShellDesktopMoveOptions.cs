using DesktopZones.Core.Desktop;

namespace DesktopZones.Shell;

/// <summary>
/// Shell 图标移动选项。AllowWrite 默认为 false，未显式开启时只做只读预演。
/// SnapshotBeforeWrite 在重新扫描并校验移动计划后、调用写入接口前执行；回调失败时会中止写入。
/// </summary>
public sealed record ShellDesktopMoveOptions(
    bool AllowWrite = false,
    Action<DesktopSnapshot>? SnapshotBeforeWrite = null);