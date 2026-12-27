using System.Windows.Threading;
using DesktopZones.Desktop;
using Microsoft.Win32;

namespace DesktopZones.App;

public partial class MainWindow
{
    private bool _needsDefaultZones;
    private bool _watchingPower;

    private void BoxEnvironmentChanged(DesktopBoxEnvironmentChange change)
    {
        if (_closed) return;
        if (change.MonitorsChanged && !_monitors.SequenceEqual(change.Monitors))
        {
            CancelDrag(refresh: false);
            SetMonitorChoices(change.Monitors);
            var created = _needsDefaultZones && SelectedMonitor is not null;
            if (created)
            {
                _needsDefaultZones = false;
                CreateInitialZones();
                if (_demo) AssignDemoIcons();
                _dirty = true;
            }
            RefreshAll(reloadEditor: created);
        }

        if (!change.DesktopAvailable)
        {
            if (BoxesRequested) SetStatus("桌面环境暂不可用，恢复后将自动显示收纳框。原布局与归属保留。");
            return;
        }

        if (change.DesktopChanged && BoxesRequested && _boxes?.IsAttached == true)
            SetStatus("桌面已恢复，收纳框已重新显示。原布局与归属保留。");
        if (change.DesktopChanged || change.MonitorsChanged) ScheduleEnvironmentScan();
    }

    private void SetMonitorChoices(IReadOnlyList<DesktopMonitorInfo> monitors)
    {
        var previewId = SelectedMonitor?.DeviceName;
        var editedMonitorId = (ZoneMonitor.SelectedItem as ZoneMonitorChoice)?.DeviceName ?? SelectedZone?.MonitorId;
        var refreshing = _refreshing;
        _refreshing = true;
        try
        {
            _monitors = monitors.OrderBy(monitor => monitor.DeviceName, StringComparer.OrdinalIgnoreCase).ToArray();
            PreviewMonitor.ItemsSource = _monitors;
            PreviewMonitor.SelectedItem = _monitors.FirstOrDefault(monitor => SameDisplay(monitor.DeviceName, previewId))
                ?? PrimaryMonitor;
            SetEditorMonitorChoice(editedMonitorId);
        }
        finally { _refreshing = refreshing; }
    }

    private DesktopMonitorInfo? PrimaryMonitor => _monitors.FirstOrDefault(monitor => monitor.IsPrimary) ?? _monitors.FirstOrDefault();

    private DesktopMonitorInfo? MonitorForPreview(string? savedMonitorId) => _monitors
        .FirstOrDefault(monitor => SameDisplay(monitor.DeviceName, savedMonitorId)) ?? PrimaryMonitor;

    private void SetEditorMonitorChoice(string? monitorId)
    {
        var choices = _monitors.Select(monitor => new ZoneMonitorChoice(monitor.DeviceName, monitor)).ToList();
        var selected = choices.FirstOrDefault(choice => SameDisplay(choice.DeviceName, monitorId));
        if (selected is null && monitorId is not null)
        {
            selected = new ZoneMonitorChoice(monitorId, null);
            choices.Add(selected);
        }
        ZoneMonitor.ItemsSource = choices;
        ZoneMonitor.SelectedItem = selected;
    }

    private static bool SameDisplay(string? left, string? right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private void StartDesktopPowerWatch()
    {
        SystemEvents.PowerModeChanged += DesktopPowerModeChanged;
        _watchingPower = true;
    }

    private void StopDesktopPowerWatch()
    {
        if (!_watchingPower) return;
        SystemEvents.PowerModeChanged -= DesktopPowerModeChanged;
        _watchingPower = false;
    }

    private void DesktopPowerModeChanged(object sender, PowerModeChangedEventArgs args)
    {
        if (args.Mode != PowerModes.Resume || Dispatcher.HasShutdownStarted) return;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, ResumeDesktop);
    }

    private void ResumeDesktop()
    {
        if (_closed) return;
        CancelDrag();
        _boxes?.ResumeDesktop();
        _desktopWatcher?.Reconnect();
        // 休眠可能漏掉文件事件：重新扫描，但不猜测丢失事件之间的重命名关系。
        OnDesktopFolderChanged(null, missedEvents: true);
        ScheduleEnvironmentScan();
    }

    private sealed record ZoneMonitorChoice(string DeviceName, DesktopMonitorInfo? Monitor)
    {
        public string Label => Monitor is null ? $"{DeviceName}（离线，保留位置）" : DeviceName;
    }
}
