using System.IO;
using System.Windows.Threading;
using DesktopZones.Core.Desktop;
using DesktopZones.Core.Zones;
using DesktopZones.Desktop;

namespace DesktopZones.App;

public partial class MainWindow
{
    private static readonly TimeSpan DesktopChangeDelay = TimeSpan.FromMilliseconds(650);
    private readonly List<DesktopPathRename> _pendingDesktopRenames = [];
    private DesktopFolderWatcher? _desktopWatcher;
    private DispatcherTimer? _desktopRefreshTimer;
    private bool _automaticScanRunning;
    private bool _renameBatchIncomplete;
    private int _desktopChangeRevision;
    private int _autoRefreshRetries;
    private bool _recoveringDesktop;

    private void StartDesktopWatch(IEnumerable<string> directories, Func<Task<DesktopSnapshot>> readSnapshot)
    {
        _desktopRefreshTimer = new DispatcherTimer(DispatcherPriority.Background);
        _desktopRefreshTimer.Tick += async (_, _) => await RefreshDesktopAutomaticallyAsync(readSnapshot);
        _desktopWatcher = new DesktopFolderWatcher(Dispatcher, directories, OnDesktopFolderChanged);
        _desktopWatcher.EnsureWatching();
    }

    private void OnDesktopFolderChanged(DesktopPathRename? rename, bool missedEvents)
    {
        _desktopChangeRevision++;
        _autoRefreshRetries = 0;
        if (missedEvents || _pendingDesktopRenames.Count >= 256)
        {
            _renameBatchIncomplete = true;
            _pendingDesktopRenames.Clear();
        }
        if (!_renameBatchIncomplete && rename is not null) _pendingDesktopRenames.Add(rename);
        ScheduleDesktopRefresh(DesktopChangeDelay);
    }

    private void ScheduleDesktopRefresh(TimeSpan delay)
    {
        if (_closed || _desktopRefreshTimer is not { } timer) return;
        timer.Stop();
        timer.Interval = delay;
        timer.Start();
    }

    private void ScheduleEnvironmentScan()
    {
        if (_desktopRefreshTimer is null) return;
        _recoveringDesktop = true;
        _desktopChangeRevision++;
        _autoRefreshRetries = 0;
        ScheduleDesktopRefresh(DesktopChangeDelay);
    }

    private bool CanRefreshDesktop => _ready && !_closed && IsEnabled && !_desktopBusy && !_exitRequested
        && _iconPicker is null && !_layoutDialogOpen && _dragOriginal is null && _boxes?.IsInteracting != true && _boxes?.DesktopAvailable != false;

    private async Task RefreshDesktopAutomaticallyAsync(Func<Task<DesktopSnapshot>> readSnapshot)
    {
        _desktopRefreshTimer?.Stop();
        if (_closed || _automaticScanRunning || _boxes is { DesktopAvailable: false }) return;
        if (!CanRefreshDesktop)
        {
            ScheduleDesktopRefresh(DesktopChangeDelay);
            return;
        }

        _automaticScanRunning = true;
        var revision = _desktopChangeRevision;
        var previous = _snapshot;
        try
        {
            _desktopWatcher?.EnsureWatching();
            var snapshot = await readSnapshot();
            if (_closed) return;
            if (!CanRefreshDesktop || revision != _desktopChangeRevision || !ReferenceEquals(previous, _snapshot))
            {
                // 读取过程中又有事件，或用户正在拖动／使用选择窗口：等待安静后再读。
                ScheduleDesktopRefresh(DesktopChangeDelay);
                return;
            }

            EnsureCompleteSnapshot(snapshot);

            var coordinates = _demo ? default : DesktopIconCoordinateReader.Read();
            var followedRename = ApplyObservedSnapshot(snapshot);
            _coordinates = coordinates;
            _recoveringDesktop = false;
            RefreshAll(reloadEditor: false);
            SetStatus($"桌面已自动刷新 · {snapshot.Icons.Count} 个图标。" + (followedRename ? "已跟随重命名，保留原归属与顺序。" : "已有归属保留。"));
        }
        catch (Exception exception) when (IsExpected(exception))
        {
            if (_closed) return;
            if (revision != _desktopChangeRevision) ScheduleDesktopRefresh(DesktopChangeDelay);
            else if (_autoRefreshRetries < (_recoveringDesktop ? 3 : 1))
            {
                // Explorer 窗口出现时 Shell 视图可能还没准备好；短时退避，不持续刷屏或并发读取。
                ScheduleDesktopRefresh(TimeSpan.FromSeconds(1.5 * (1 << _autoRefreshRetries)));
                _autoRefreshRetries++;
            }
            else
            {
                _recoveringDesktop = false;
                SetStatus("桌面自动刷新失败，保留上次结果。可以点「重新扫描桌面」重试。" + exception.Message, true);
            }
        }
        finally
        {
            _automaticScanRunning = false;
        }
    }

    private static void EnsureCompleteSnapshot(DesktopSnapshot snapshot)
    {
        if (snapshot.DesktopWindowHandle == 0 || snapshot.Icons.Count != snapshot.ItemCount)
            throw new InvalidDataException("Explorer 本次没有返回完整的桌面图标。");
    }

    private bool ApplyObservedSnapshot(DesktopSnapshot snapshot)
    {
        var followedRename = false;
        if (!_loadFailed && snapshot.Icons.Count == snapshot.ItemCount && _pendingDesktopRenames.Count > 0)
        {
            var confirmed = DesktopIconRenameReconciler.Match(_snapshot.Icons, snapshot.Icons, _pendingDesktopRenames);
            if (confirmed.Count > 0)
            {
                var zones = DesktopIconRenameReconciler.RemapAssignments(_workspace.Zones, confirmed);
                followedRename = !zones.SequenceEqual(_workspace.Zones);
                if (followedRename)
                {
                    var next = new DesktopZoneWorkspace(zones);
                    // 后台更新不能顺带提交用户还没保存的其他编辑；保持原有未保存状态。
                    if (!_dirty) WriteConfiguration(next);
                    _workspace = next;
                }
                // 撤销用户的区域操作时，不能把已经改名的文件恢复成失效旧路径。
                var history = _undo.Reverse().Select(edit => edit with { Zones = DesktopIconRenameReconciler.RemapAssignments(edit.Zones, confirmed) }).ToArray();
                _undo.Clear();
                foreach (var edit in history) _undo.Push(edit);
            }
        }

        if (snapshot.Icons.Count == snapshot.ItemCount)
        {
            _pendingDesktopRenames.Clear();
            _renameBatchIncomplete = false;
        }
        _snapshot = snapshot;
        return followedRename;
    }

    private void StopDesktopWatch()
    {
        _desktopRefreshTimer?.Stop();
        _desktopRefreshTimer = null;
        _desktopWatcher?.Dispose();
        _desktopWatcher = null;
    }
}
