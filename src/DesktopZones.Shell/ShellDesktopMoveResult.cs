using DesktopZones.Core.Desktop;

namespace DesktopZones.Shell;

/// <summary>
/// Shell 图标位置操作结果。Moves 使用写入前重新读取的当前索引与源位置。
/// </summary>
public sealed record ShellDesktopMoveResult(
    ShellDesktopMoveStatus Status,
    bool WriteAttempted,
    IReadOnlyList<DesktopIconMove> Moves,
    DesktopSnapshot SnapshotBefore,
    DesktopSnapshot? SnapshotAfter,
    string Message,
    string? RollbackMessage)
{
    public bool IsSuccess => Status is ShellDesktopMoveStatus.DryRun or ShellDesktopMoveStatus.Applied;
}