using System.Diagnostics;
using System.Windows;
using DesktopZones.Core.Zones;
using DesktopZones.Desktop;

namespace DesktopZones.App;

public partial class MainWindow
{
    private DesktopBoxService? _boxes;

    private DesktopBoxDefinition[] CreateBoxes() => _workspace.Zones
        .Select(zone => (Zone: zone, Monitor: _monitors.FirstOrDefault(monitor => monitor.DeviceName == zone.MonitorId)))
        .Where(item => item.Monitor is not null && !item.Zone.IsCollapsed)
        .Select(item => new DesktopBoxDefinition(item.Zone, item.Monitor!, DesktopBoxContentResolver.Resolve(item.Zone, _snapshot.Icons))).ToArray();

    private void Compact_Click(object sender, RoutedEventArgs e) => Guard(() =>
    {
        Change(CompactBoxes);
        SetStatus("未锁定的框已缩小到约 360 × 280，可在桌面拖标题移动、拖右下角缩放；更多图标在框内滚动。");
    });

    private void CompactBoxes()
    {
        _workspace = new DesktopZoneWorkspace(_workspace.Zones.Select(zone =>
        {
            var monitor = _monitors.FirstOrDefault(monitor => monitor.DeviceName == zone.MonitorId);
            return monitor is null || zone.IsLocked ? zone : zone.MoveTo(DesktopBoxGeometry.Compact(zone.Bounds, monitor));
        }));
    }

    private void Box_BoundsCommitted(object? sender, DesktopBoxBoundsChangedEventArgs args)
    {
        try
        {
            CommitSavedEdit(args.ZoneId, workspace =>
            {
                workspace.MoveZone(args.ZoneId, args.Bounds);
                return true;
            });
            ReportBoxFeedback(args.ZoneId, "位置与尺寸已保存", "收纳框的位置与尺寸已保存；内容超出可见范围时可滚动浏览。");
        }
        catch (Exception exception) when (IsExpected(exception))
        {
            RefreshAll(args.ZoneId); // 拖动期间窗口已移动，写入失败时还原配置中保存的位置。
            ReportBoxFeedback(args.ZoneId, "保存失败，已还原", "未更改收纳框的位置或尺寸：" + exception.Message, error: true);
        }
    }

    private void Box_FilesDropped(object? sender, DesktopBoxFilesDroppedEventArgs args)
    {
        try
        {
            EnsureSavedEditAvailable();
            var zone = _workspace.GetZone(args.ZoneId);
            var resolved = DesktopBoxDropResolver.Resolve(args.Paths, _snapshot.Icons);
            if (resolved.Identities.Count == 0)
            {
                ReportBoxFeedback(zone.Id, "未找到匹配的桌面图标", "仅接收已扫描到的桌面文件、文件夹和快捷方式。新建或重命名后请先重新扫描。", error: true);
                return;
            }

            var existing = zone.IconIdentities.ToHashSet(StringComparer.Ordinal);
            var added = resolved.Identities.Where(identity => !existing.Contains(identity)).ToArray();
            if (added.Length > 0)
            {
                CommitSavedEdit(zone.Id, workspace =>
                {
                    foreach (var identity in added) workspace.AssignIcon(zone.Id, identity);
                    return true;
                });
            }

            args.Accepted = true;
            var label = added.Length > 0 ? $"已收纳 {added.Length} 项并保存" : "入口已在此框中";
            if (resolved.RejectedCount > 0) label += $" · 跳过 {resolved.RejectedCount} 项";
            ReportBoxFeedback(zone.Id, label, label + "。原文件与桌面图标保持不变。");
        }
        catch (Exception exception) when (IsExpected(exception))
        {
            ReportBoxFeedback(args.ZoneId, "未添加入口", "未更改图标归属：" + exception.Message, error: true);
        }
    }

    private void Box_ItemRemovalRequested(string zoneId, DesktopBoxEntry entry)
    {
        try
        {
            if (_workspace.FindZoneIdForIcon(entry.Identity) != zoneId) return;
            CommitSavedEdit(zoneId, workspace => workspace.UnassignIcon(entry.Identity));
            ReportBoxFeedback(zoneId, "已移出收纳框并保存", "已移出入口并保存。可撤销；原文件和桌面图标保留。");
        }
        catch (Exception exception) when (IsExpected(exception))
        {
            ReportBoxFeedback(zoneId, "未移出入口", "未更改图标归属：" + exception.Message, error: true);
        }
    }

    private void Box_ItemPlacementRequested(object? sender, DesktopBoxItemPlacementEventArgs args)
    {
        try
        {
            if (args.SourceZoneId == args.TargetZoneId)
            {
                if (args.AnchorIdentity is not null) SaveIconOrder(args.SourceZoneId, args.Identity, args.AnchorIdentity, args.InsertAfter);
                return;
            }

            var target = _workspace.GetZone(args.TargetZoneId);
            CommitSavedEdit(target.Id, workspace =>
            {
                workspace.TransferIcon(args.SourceZoneId, target.Id, args.Identity, args.AnchorIdentity, args.InsertAfter);
                return true;
            });
            ReportBoxFeedback(target.Id, "已移入并保存", $"已移入「{target.Title}」并保存。可撤销；原文件不动。");
        }
        catch (Exception exception) when (IsExpected(exception))
        {
            var detail = args.SourceZoneId == args.TargetZoneId ? "原顺序不变：" : "原归属不变：";
            ReportBoxFeedback(args.TargetZoneId, "未移动图标入口", detail + exception.Message, error: true);
        }
    }

    private bool CommitSavedEdit(string zoneId, Func<DesktopZoneWorkspace, bool> change)
    {
        EnsureSavedEditAvailable();
        CancelDrag();
        var before = _workspace.Zones.ToArray();
        var next = new DesktopZoneWorkspace(before);
        if (!change(next)) return false;
        // 成功写入配置后才刷新收纳框；无变化时不写盘或创建撤销记录。
        WriteConfiguration(next);
        _workspace = next;
        _undo.Push(new UndoEntry(before, AutoSaved: true));
        _dirty = false;
        RefreshAll(zoneId);
        return true;
    }

    private void EnsureSavedEditAvailable()
    {
        if (!_ready || !IsEnabled || _desktopBusy || _exitRequested)
            throw new InvalidOperationException("请等待当前操作完成后重试。");
        if (_loadFailed)
            throw new InvalidOperationException("原配置加载失败，为保护原文件，本次不能自动保存。");
    }

    private void ReportBoxFeedback(string zoneId, string label, string detail, bool error = false)
    {
        _boxes?.ShowFeedback(zoneId, label, detail, error);
        SetStatus(detail, error);
    }

    private void Box_ItemInvoked(string zoneId, DesktopBoxEntry entry)
    {
        if (!entry.CanOpen) return;
        try
        {
            if (_smoke || _demo)
            {
                ReportBoxFeedback(zoneId, "演示入口", "演示入口：" + entry.DisplayName);
                return;
            }
            var target = entry.Icon!.FileSystemPath;
            if (string.IsNullOrWhiteSpace(target))
            {
                target = entry.Icon.ParsingName;
                if (target?.StartsWith("::{", StringComparison.Ordinal) == true) target = "shell:" + target;
            }
            if (string.IsNullOrWhiteSpace(target)) throw new InvalidOperationException("该图标没有可打开的路径，请重新扫描。");
            Process.Start(new ProcessStartInfo { FileName = target, UseShellExecute = true });
            SetStatus("已打开：" + entry.DisplayName);
        }
        catch (Exception exception) when (IsExpected(exception))
        {
            ReportBoxFeedback(zoneId, "打开失败", exception.Message, error: true);
        }
    }
}
