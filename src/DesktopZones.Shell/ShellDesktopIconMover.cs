using DesktopZones.Core.Desktop;

namespace DesktopZones.Shell;

/// <summary>
/// 显式执行桌面图标位置移动。默认只读预演，只有 AllowWrite 为 true 时才调用 Shell 写入接口。
/// 写入前后均重新读取当前桌面视图，失败时尝试按原快照整批回滚。
/// </summary>
public sealed class ShellDesktopIconMover
{
    public ShellDesktopMoveResult Apply(
        DesktopIconMovePlan plan,
        ShellDesktopMoveOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(plan);
        options ??= new ShellDesktopMoveOptions();
        if (options.AllowWrite && options.SnapshotBeforeWrite is null)
        {
            throw new ArgumentException("执行真实图标位置写入前必须提供原位置快照保存回调。", nameof(options));
        }

        if (plan.Moves is null || plan.Moves.Count == 0)
        {
            throw new ArgumentException("移动计划不能为空。", nameof(plan));
        }

        var requests = plan.Moves
            .Select(move => new DesktopIconMoveRequest(move.IconIdentity, move.TargetPosition))
            .ToArray();

        using var session = ShellDesktopViewSession.Open();
        var snapshotBefore = session.ReadSnapshot();
        var effectivePlan = DesktopIconMovePlanner.CreatePlan(snapshotBefore, requests);

        if (!options.AllowWrite)
        {
            return new ShellDesktopMoveResult(
                ShellDesktopMoveStatus.DryRun,
                WriteAttempted: false,
                effectivePlan.Moves,
                snapshotBefore,
                SnapshotAfter: null,
                $"只读预演：已按当前桌面重新校验 {effectivePlan.Moves.Count} 个图标，未执行任何写入。",
                RollbackMessage: null);
        }

        if (options.SnapshotBeforeWrite is not null)
        {
            try
            {
                options.SnapshotBeforeWrite(snapshotBefore);
            }
            catch (Exception exception)
            {
                return new ShellDesktopMoveResult(
                    ShellDesktopMoveStatus.Failed,
                    WriteAttempted: false,
                    effectivePlan.Moves,
                    snapshotBefore,
                    SnapshotAfter: null,
                    $"写入前保存快照失败，已中止且未写入：{exception.Message}",
                    RollbackMessage: null);
            }
        }

        int hresult;
        try
        {
            hresult = session.SelectAndPositionItems(effectivePlan.Moves);
        }
        catch (ShellPositioningException exception) when (!exception.WriteAttempted)
        {
            return new ShellDesktopMoveResult(
                ShellDesktopMoveStatus.Failed,
                WriteAttempted: false,
                effectivePlan.Moves,
                snapshotBefore,
                SnapshotAfter: null,
                exception.Message,
                RollbackMessage: null);
        }
        catch (Exception exception)
        {
            return TryRollback(
                session,
                snapshotBefore,
                effectivePlan.Moves,
                $"写入调用失败：{exception.Message}",
                latestSnapshot: null);
        }

        if (hresult < 0)
        {
            return TryRollback(
                session,
                snapshotBefore,
                effectivePlan.Moves,
                ShellDesktopException.FormatHResultMessage(
                    "IFolderView.SelectAndPositionItems",
                    hresult),
                latestSnapshot: null);
        }

        DesktopSnapshot snapshotAfter;
        IReadOnlyList<DesktopIconPositionMismatch> mismatches;
        try
        {
            snapshotAfter = session.ReadSnapshot();
            mismatches = DesktopIconMoveVerifier.Verify(snapshotAfter, effectivePlan.Moves);
        }
        catch (Exception exception)
        {
            return TryRollback(
                session,
                snapshotBefore,
                effectivePlan.Moves,
                $"写入后重新读取桌面快照失败：{exception.Message}",
                latestSnapshot: null);
        }

        if (mismatches.Count > 0)
        {
            var detail = string.Join("；", mismatches.Select(FormatMismatch));
            return TryRollback(
                session,
                snapshotBefore,
                effectivePlan.Moves,
                $"写入后位置校验失败：{detail}",
                snapshotAfter);
        }

        return new ShellDesktopMoveResult(
            ShellDesktopMoveStatus.Applied,
            WriteAttempted: true,
            effectivePlan.Moves,
            snapshotBefore,
            snapshotAfter,
            $"已写入并重新扫描确认 {effectivePlan.Moves.Count} 个图标的新位置。",
            RollbackMessage: null);
    }

    private static ShellDesktopMoveResult TryRollback(
        ShellDesktopViewSession session,
        DesktopSnapshot snapshotBefore,
        IReadOnlyList<DesktopIconMove> effectiveMoves,
        string failureMessage,
        DesktopSnapshot? latestSnapshot)
    {
        var rollbackRequests = effectiveMoves
            .Select(move => new DesktopIconMoveRequest(move.IconIdentity, move.SourcePosition))
            .ToArray();
        DesktopSnapshot? snapshotAfterRollback = latestSnapshot;
        string? rollbackMessage;

        try
        {
            var currentSnapshot = latestSnapshot ?? session.ReadSnapshot();
            var rollbackPlan = DesktopIconMovePlanner.CreatePlan(currentSnapshot, rollbackRequests);
            var hresult = session.SelectAndPositionItems(rollbackPlan.Moves);

            if (hresult < 0)
            {
                rollbackMessage = ShellDesktopException.FormatHResultMessage(
                    "回滚 IFolderView.SelectAndPositionItems",
                    hresult);
            }
            else
            {
                snapshotAfterRollback = session.ReadSnapshot();
                var mismatches = DesktopIconMoveVerifier.Verify(
                    snapshotAfterRollback,
                    rollbackPlan.Moves);

                if (mismatches.Count == 0)
                {
                    return new ShellDesktopMoveResult(
                        ShellDesktopMoveStatus.RolledBack,
                        WriteAttempted: true,
                        effectiveMoves,
                        snapshotBefore,
                        snapshotAfterRollback,
                        $"{failureMessage} 已尝试整批回滚并恢复原位置。",
                        "回滚成功，已重新扫描确认原位置。");
                }

                rollbackMessage = "回滚后位置校验失败："
                    + string.Join("；", mismatches.Select(FormatMismatch));
            }
        }
        catch (Exception exception)
        {
            rollbackMessage = $"回滚过程异常：{exception.Message}";
        }

        return new ShellDesktopMoveResult(
            ShellDesktopMoveStatus.RollbackFailed,
            WriteAttempted: true,
            effectiveMoves,
            snapshotBefore,
            snapshotAfterRollback,
            $"{failureMessage} 自动回滚未完成，请使用移动前保存的快照进行恢复。",
            rollbackMessage);
    }

    private static string FormatMismatch(DesktopIconPositionMismatch mismatch)
    {
        var actual = mismatch.ActualPosition is { } position
            ? $"({position.X}, {position.Y})"
            : "未知";

        return $"{mismatch.IconIdentity} 期望 "
            + $"({mismatch.ExpectedPosition.X}, {mismatch.ExpectedPosition.Y})，"
            + $"实际 {actual}（{mismatch.Reason}）";
    }
}
