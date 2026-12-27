using System.IO;
using System.Threading;
using System.Windows;
using DesktopZones.Core.Desktop;
using DesktopZones.Core.Zones;
using DesktopZones.Desktop;
using DesktopZones.Infrastructure.Snapshots;
using DesktopZones.Shell;

namespace DesktopZones.App;

public partial class MainWindow
{
    private bool _desktopBusy;
    private bool _positionsApplied;
    private DesktopIconCoordinateSpace _coordinates;
    private readonly DesktopLayoutRecoveryStore _recoveryStore = new();
    private string RecoveryPath => Path.Combine(Path.GetDirectoryName(_configPath)!, "last-desktop-layout.json");

    private DesktopZoneMonitor[] LayoutMonitors() => _monitors.Select(monitor =>
        new DesktopZoneMonitor(monitor.DeviceName, monitor.Bounds, monitor.WorkArea, monitor.IsPrimary)).ToArray();

    private async void ApplyDesktop_Click(object sender, RoutedEventArgs e)
    {
        if (!_ready || _desktopBusy || _demo || _smoke || _loadFailed)
        {
            return;
        }

        await RunDesktopOperationAsync(async () =>
        {
            SetMonitorChoices(new DesktopMonitorEnumerator().Enumerate());
            _coordinates = DesktopIconCoordinateReader.Read();
            _snapshot = await ReadSnapshotAsync();
            RefreshAll();
            var workspace = new DesktopZoneWorkspace(_workspace.Zones);
            var monitors = LayoutMonitors();
            var coordinates = _coordinates;
            var layout = DesktopZoneApplicationPlanner.CreateLayout(_snapshot, monitors, workspace, coordinates);
            var plan = DesktopZoneApplicationPlanner.CreateMovePlan(_snapshot, layout, coordinates);
            if (MessageBox.Show(this,
                $"将 {plan.Moves.Count} 个已分配的文件夹或快捷方式图标排进区域。\n\n程序只改变图标显示位置；文件路径保持不变。\n会先保存原位置，之后可点击“恢复原位置”。\n\n是否应用到真实桌面？",
                "应用区域布局", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
            {
                SetStatus("已取消应用，当前显示的是布局预览。");
                return;
            }

            SetStatus("正在备份原位置并应用区域布局，请稍候…");
            var archive = Path.Combine(Path.GetDirectoryName(_configPath)!, "layout-history",
                DateTimeOffset.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N"));
            var recoveryPath = RecoveryPath;
            var result = await RunShellAsync(() => new ShellDesktopIconMover().Apply(plan,
                new ShellDesktopMoveOptions(AllowWrite: true, SnapshotBeforeWrite: before =>
                {
                    EnsureEnvironment(coordinates, monitors);
                    var currentLayout = DesktopZoneApplicationPlanner.CreateLayout(before, monitors, workspace, coordinates);
                    var checkedPlan = DesktopZoneApplicationPlanner.CreateMovePlan(before, currentLayout, coordinates);
                    if (!SameTargets(plan, checkedPlan))
                    {
                        throw new InvalidOperationException("桌面图标或网格发生变化，已停止应用。请重新查看预览后再应用。");
                    }

                    new DesktopSnapshotStore().Save(Path.Combine(archive, "full-desktop-before.json"), before);
                    _recoveryStore.Save(Path.Combine(archive, "recovery.json"), before, checkedPlan.Moves, coordinates, monitors);
                    _recoveryStore.Save(recoveryPath, before, checkedPlan.Moves, coordinates, monitors);
                })));
            _snapshot = result.SnapshotAfter ?? result.SnapshotBefore;
            _positionsApplied = result.Status == ShellDesktopMoveStatus.Applied;
            RefreshAll();
            var backgroundError = "";
            if (_positionsApplied && !BoxesRequested)
            {
                Layer_Click(this, new RoutedEventArgs());
                if (_boxes?.IsAttached != true)
                {
                    backgroundError = " 分区背景未能显示，请重新开启背景。";
                }
            }

            SetStatus(result.Message + backgroundError + (_positionsApplied
                ? " 最小化窗口查看桌面；需要撤销时点击“恢复原位置”。"
                : " 请查看提示；原位置快照保存在 layout-history 目录。"), !_positionsApplied);
        });
    }

    private async void RestoreDesktop_Click(object sender, RoutedEventArgs e)
    {
        if (!_ready || _desktopBusy || _demo || _smoke)
        {
            return;
        }

        await RunDesktopOperationAsync(async () =>
        {
            var saved = _recoveryStore.Load(RecoveryPath);
            SetMonitorChoices(new DesktopMonitorEnumerator().Enumerate());
            var monitors = LayoutMonitors();
            var coordinates = DesktopIconCoordinateReader.Read();
            saved.EnsureSameDisplayEnvironment(coordinates, monitors);
            var current = await ReadSnapshotAsync();
            var plan = DesktopIconMovePlanner.CreateRestorePlan(current, saved.Snapshot);
            if (MessageBox.Show(this, $"将恢复上次整理的 {plan.Moves.Count} 个图标到备份位置。\n区域配置和文件路径保持不变。\n\n是否恢复？",
                "恢复原位置", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
            {
                return;
            }

            SetStatus("正在恢复图标原位置…");
            var backupPath = Path.Combine(Path.GetDirectoryName(_configPath)!, "layout-history",
                "before-restore-" + Guid.NewGuid().ToString("N") + ".json");
            var result = await RunShellAsync(() => new ShellDesktopIconMover().Apply(plan,
                new ShellDesktopMoveOptions(AllowWrite: true, SnapshotBeforeWrite: before =>
                {
                    EnsureEnvironment(coordinates, monitors);
                    new DesktopSnapshotStore().Save(backupPath, before);
                })));
            _snapshot = result.SnapshotAfter ?? result.SnapshotBefore;
            _coordinates = coordinates;
            if (result.Status == ShellDesktopMoveStatus.Applied)
            {
                _positionsApplied = false;
            }

            RefreshAll();
            SetStatus(result.Status == ShellDesktopMoveStatus.Applied
                ? "已恢复上次整理图标的原位置。区域归属仍保留，可再次应用。"
                : result.Message, result.Status != ShellDesktopMoveStatus.Applied);
        });
    }

    private async Task RunDesktopOperationAsync(Func<Task> operation)
    {
        _desktopBusy = true;
        IsEnabled = false;
        try
        {
            await operation();
        }
        catch (Exception exception) when (IsExpected(exception))
        {
            SetStatus(exception.Message, true);
        }
        finally
        {
            _desktopBusy = false;
            IsEnabled = true;
            UpdateTitle();
        }
    }

    private static void EnsureEnvironment(DesktopIconCoordinateSpace coordinates, IReadOnlyList<DesktopZoneMonitor> monitors)
    {
        var current = new DesktopMonitorEnumerator().Enumerate().Select(monitor =>
            new DesktopZoneMonitor(monitor.DeviceName, monitor.Bounds, monitor.WorkArea, monitor.IsPrimary)).ToArray();
        if (coordinates != DesktopIconCoordinateReader.Read()
            || !monitors.OrderBy(monitor => monitor.Id, StringComparer.Ordinal).SequenceEqual(current.OrderBy(monitor => monitor.Id, StringComparer.Ordinal)))
        {
            throw new InvalidOperationException("显示器环境已变化，已停止位置写入。请重新扫描桌面。");
        }
    }

    private static bool SameTargets(DesktopIconMovePlan left, DesktopIconMovePlan right) =>
        left.Moves.Select(move => (move.IconIdentity, move.TargetPosition))
            .SequenceEqual(right.Moves.Select(move => (move.IconIdentity, move.TargetPosition)));

    private static Task<T> RunShellAsync<T>(Func<T> action)
    {
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { completion.SetResult(action()); }
            catch (Exception exception) { completion.SetException(exception); }
        })
        { IsBackground = true, Name = "DesktopZones Shell operation" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return completion.Task;
    }
}
