using System.IO;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using DesktopZones.Core.Desktop;
using DesktopZones.Core.Geometry;
using DesktopZones.Core.Zones;
using DesktopZones.Desktop;

namespace DesktopZones.App;

public partial class MainWindow
{
    private async Task RunRecoverySmokeAsync(string output, List<string> report)
    {
        // 实际 WPF 窗口，注入系统观察；不重启 Explorer，不更改屏幕配置，不读取用户布局。
        var nativeHost = new DesktopHostLocator().Locate();
        var primary = PrimaryMonitor!;
        var secondary = _monitors.FirstOrDefault(monitor => !monitor.IsPrimary) ?? primary with { DeviceName = "Smoke Secondary", IsPrimary = false };
        var icons = _snapshot.Icons.Select(DesktopIconIdentityResolver.Resolve).ToArray();
        var homeBounds = DesktopBoxGeometry.DefaultBounds(secondary, 1);
        var home = new DesktopZone("recovery-offline", "副屏测试区域", secondary.DeviceName, homeBounds, iconIdentities: icons);
        var existing = new DesktopZone("recovery-primary", "主屏测试区域", primary.DeviceName, DesktopBoxGeometry.DefaultBounds(primary, 0));
        _workspace = new DesktopZoneWorkspace([existing, home]);
        SetMonitorChoices([primary]);
        RefreshAll(home.Id);
        SaveConfiguration();
        var saved = File.ReadAllBytes(_configPath);
        var savedAt = File.GetLastWriteTimeUtc(_configPath);

        DesktopHostInfo? observedHost = null;
        IReadOnlyList<DesktopMonitorInfo> observedMonitors = [primary];
        var service = new DesktopBoxService(() => observedHost, () => observedMonitors);
        StartBoxService(service, showBoxes: true);
        Check(BoxesRequested && !service.IsAttached && service.Windows.Count == 0 && service.LastError is not null,
            "启动时 Explorer 暂不可用，保留显示请求，收纳服务继续等待");

        observedHost = nativeHost;
        await WaitForAsync(() => service.IsAttached);
        var window = service.Windows.Single(box => box.Definition.Zone.Id == home.Id);
        var companion = service.Windows.Single(box => box.Definition.Zone.Id == existing.Id);
        var originalHandle = window.WindowHandle;
        var move = (Thumb)window.FindName("MoveThumb");
        var resize = (Thumb)window.FindName("ResizeThumb");
        Check(window.Placement.IsTemporary && window.Placement.Monitor == primary && window.IsVisible
            && !window.PhysicalBounds.IntersectsWith(companion.PhysicalBounds), "初始离线的区域在主屏空位临时显示，不挤走原有区域");
        Check(!move.IsEnabled && !resize.IsVisible && window.ItemCount == icons.Length, "临时框只冻结位置和大小，原有图标仍可访问");
        Check(ZoneMonitor.SelectedItem is ZoneMonitorChoice { Monitor: null } offline && offline.DeviceName == secondary.DeviceName,
            "管理页明确显示原屏离线，不把所属显示器改成主屏");
        Box_BoundsCommitted(service, new DesktopBoxBoundsChangedEventArgs(home.Id, primary.DeviceName, new NormalizedRect(0.1, 0.1, 0.2, 0.2)));
        Check(_workspace.GetZone(home.Id).Bounds == homeBounds && File.ReadAllBytes(_configPath).SequenceEqual(saved),
            "即使收到临时屏的位置提交，也不会修改原布局");
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        SaveImage(window, Path.Combine(output, "recovery-fallback.png"));

        ZoneTitle.Text = "尚未应用的标题";
        observedMonitors = [primary, secondary];
        await WaitForAsync(() => !window.Placement.IsTemporary);
        var expectedHome = DesktopBoxGeometry.ClampToWorkArea(homeBounds.ToPixelRect(secondary.Bounds), secondary);
        Check(window.WindowHandle == originalHandle && window.PhysicalBounds == expectedHome && IsOnScreenAt(window, expectedHome)
            && move.IsEnabled && ZoneTitle.Text == "尚未应用的标题", "副屏回来后复用窗口、恢复位置及拖动，不覆盖正在编辑的表单");

        var smaller = secondary with { WorkArea = secondary.WorkArea with { Width = Math.Min(450, secondary.WorkArea.Width) } };
        move.RaiseEvent(new DragStartedEventArgs(0, 0) { RoutedEvent = Thumb.DragStartedEvent });
        Check(window.IsManipulating, "用模拟手势进入框体拖动态，不接管真实鼠标");
        observedMonitors = [primary, smaller];
        await WaitForAsync(() => window.Placement.Monitor == smaller);
        move.RaiseEvent(new DragCompletedEventArgs(0, 0, false) { RoutedEvent = Thumb.DragCompletedEvent });
        Check(window.PhysicalBounds.Right <= smaller.WorkArea.Right && window.PhysicalBounds.X >= smaller.WorkArea.X
            && !window.IsManipulating && _workspace.GetZone(home.Id).Bounds == homeBounds, "工作区途中变化会取消拖动，并裁剪到可见范围而不写盘");
        observedMonitors = [primary];
        await WaitForAsync(() => window.Placement.IsTemporary);
        Check(window.WindowHandle == originalHandle && window.IsVisible, "运行时拔掉副屏后，收纳框回到主屏，不丢内容");
        observedMonitors = [primary, secondary];
        await WaitForAsync(() => !window.Placement.IsTemporary);
        Check(window.PhysicalBounds == expectedHome && window.Definition.Items.Select(entry => entry.Identity).SequenceEqual(icons),
            "再次连上副屏后还原原坐标和图标顺序");

        observedMonitors = [];
        await WaitForAsync(() => !window.IsVisible && _monitors.Count == 0);
        Check(BoxesRequested && window.WindowHandle == originalHandle && _workspace.Zones.Count == 2, "短暂无可用显示器时等待，不删除框或归属");
        observedMonitors = [primary, secondary];
        await WaitForAsync(() => service.IsAttached);
        Check(window.WindowHandle == originalHandle && window.PhysicalBounds == expectedHome, "显示器恢复后自动找回同一窗口和原位置");

        var reads = 0;
        var failures = 0;
        StartDesktopWatch([], () =>
        {
            reads++;
            if (failures > 0)
            {
                failures--;
                throw new IOException("模拟桌面窗口已出现，但 Shell 图标视图还没准备好");
            }
            return Task.FromResult(_snapshot with { DesktopWindowHandle = 1 });
        });
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        window.ScrollToEnd();
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        var offset = window.VerticalOffset;
        observedHost = null;
        await WaitForAsync(() => !window.IsVisible);
        Check(BoxesRequested && window.WindowHandle == originalHandle && reads == 0, "Explorer 暂不可用时只挂起自己的收纳框，不清空视图或扫描");
        failures = 2;
        observedHost = nativeHost with { ViewProcessId = nativeHost.ViewProcessId + 1 };
        await WaitForAsync(() => window.IsVisible && _snapshot.DesktopWindowHandle == 1 && reads >= 3);
        Check(window.WindowHandle == originalHandle && window.VerticalOffset == offset
            && window.Definition.Items.Select(entry => entry.Identity).SequenceEqual(icons), "Explorer 恢复后自动显示、重新只读扫描，保留顺序与滚动位置");

        ToggleBoxes();
        var beforeResume = reads;
        observedMonitors = [primary];
        ResumeDesktop();
        await WaitForAsync(() => reads > beforeResume);
        Check(!BoxesRequested && service.Windows.Count == 0 && _monitors.Count == 1, "唤醒会重新检查屏幕和图标，不擅自显示手动隐藏的框");
        ToggleBoxes();
        Check(service.IsAttached && service.Windows.Single(box => box.Definition.Zone.Id == home.Id).Placement.IsTemporary,
            "重新显示时使用当前屏幕，不跑回已经离线的位置");

        var restored = _store.Load(_configPath).GetZone(home.Id);
        Check(File.ReadAllBytes(_configPath).SequenceEqual(saved) && File.GetLastWriteTimeUtc(_configPath) == savedAt && !_dirty
            && restored.MonitorId == secondary.DeviceName && restored.Bounds == homeBounds && restored.IconIdentities.SequenceEqual(icons),
            "整个恢复过程未写配置；磁盘中的原显示器、位置和排序完全保留");

        void Check(bool condition, string label)
        {
            if (!condition) throw new InvalidOperationException(label + "；状态：" + StatusText.Text);
            report.Add("PASS: " + label);
        }

        static async Task WaitForAsync(Func<bool> condition)
        {
            for (var attempt = 0; attempt < 100 && !condition(); attempt++) await Task.Delay(80);
            if (!condition()) throw new InvalidOperationException("等待桌面环境恢复超时。");
        }

        static bool IsOnScreenAt(DesktopBoxWindow box, PixelRect expected) => box.ActualPhysicalBounds is { } actual
            && Math.Abs(actual.X - expected.X) <= 1 && Math.Abs(actual.Y - expected.Y) <= 1
            && Math.Abs(actual.Width - expected.Width) <= 1 && Math.Abs(actual.Height - expected.Height) <= 1;
    }
}
