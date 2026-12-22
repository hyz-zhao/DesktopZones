using System.Diagnostics;
using System.IO;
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

    private void Box_BoundsCommitted(object? sender, DesktopBoxBoundsChangedEventArgs args) => Guard(() =>
    {
        var zone = _workspace.GetZone(args.ZoneId);
        if (zone.IsLocked) return;
        Change(() => ReplaceZone(zone.MoveTo(args.Bounds)), zone.Id);
        // 拖动结束才保存一次，不在每帧写盘。失败时保留未保存状态并明确提示。
        if (!_loadFailed)
        {
            _store.Save(_configPath, _workspace);
            _dirty = false;
            UpdateTitle();
        }
        SetStatus("收纳框的位置与大小已保存；内容超出可见范围时可滚动浏览。");
    });

    private void Box_ManageRequested(string zoneId)
    {
        WindowState = WindowState.Normal;
        Show();
        Activate();
        RefreshAll(zoneId);
    }

    private void Box_ItemInvoked(string zoneId, DesktopBoxEntry entry) => Guard(() =>
    {
        if (_smoke || _demo || !entry.CanOpen)
        {
            SetStatus("演示入口：" + entry.DisplayName);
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
    });
}
