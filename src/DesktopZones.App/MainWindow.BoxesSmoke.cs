using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DesktopZones.Core.Desktop;
using DesktopZones.Core.Zones;
using DesktopZones.Desktop;

namespace DesktopZones.App;

public partial class MainWindow
{
    private async Task RunBoxesSmokeAsync(string output, List<string> report)
    {
        var monitor = _monitors.First(item => item.IsPrimary);
        var samples = Enumerable.Range(0, 48).Select(index => new DesktopIcon(index,
            index < _snapshot.Icons.Count ? _snapshot.Icons[index].DisplayName : $"项目资料 {index + 1:D2}",
            $"demo:scroll-{index}", null, null, index % 3 == 0 ? DesktopIconKind.Folder : DesktopIconKind.Shortcut, default)).ToArray();
        _snapshot = _snapshot with { Icons = samples, ItemCount = samples.Length };
        var box = new DesktopZone("scroll-smoke", "工作与学习", monitor.DeviceName, DesktopBoxGeometry.DefaultBounds(monitor, 0),
            iconIdentities: samples.Select(DesktopIconIdentityResolver.Resolve));
        _workspace = new DesktopZoneWorkspace([box]);
        RefreshAll(box.Id);
        using var service = new DesktopBoxService();
        var invocationCount = 0;
        service.ItemInvoked += (_, _) => invocationCount++; // 只计数，不调用系统打开。
        service.Start(CreateBoxes());
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        var window = service.Windows.Single();
        window.UpdateLayout();
        Check(service.IsAttached && window.ItemCount == 48, "小框保留全部 48 项而非首屏裁剪丢失");
        Check(window.ScrollableHeight > 0, "内容超高时产生可滚动范围");
        SaveImage(window, Path.Combine(output, "box-first-page.png"));
        window.ScrollToEnd();
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        Check(window.VerticalOffset > 0, "滚动到底部可访问首屏外图标");
        SaveImage(window, Path.Combine(output, "box-scrolled.png"));
        var originalHandle = window.WindowHandle;
        service.UpdateBoxes(CreateBoxes());
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        Check(service.Windows.Single().WindowHandle == originalHandle && window.VerticalOffset > 0, "刷新内容复用窗口并保留滚动位置");
        var button = FindVisual<Button>(window).First(item => item.Style == window.FindResource("ItemButton"));
        button.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
        { RoutedEvent = Control.MouseDoubleClickEvent });
        Check(invocationCount == 1, "双击入口发出一次打开事件（演示不启动外部程序）");
        var small = box.MoveTo(DesktopBoxGeometry.ToNormalized(DesktopBoxGeometry.ClampToWorkArea(
            window.PhysicalBounds with { Width = (int)(260 * monitor.DpiScaleX), Height = (int)(190 * monitor.DpiScaleY) }, monitor), monitor));
        _workspace = new DesktopZoneWorkspace([small]);
        service.UpdateBoxes(CreateBoxes());
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        window.UpdateLayout();
        Check(window.ItemCount == 48 && window.ScrollableHeight > 0
            && window.Definition.Items.Select(entry => entry.Identity).SequenceEqual(box.IconIdentities), "缩小框重新换行，保留全部图标和顺序");
        _workspace = new DesktopZoneWorkspace([small.SetLocked(true)]);
        service.UpdateBoxes(CreateBoxes());
        var thumbs = FindVisual<Thumb>(window).ToArray();
        Check(!thumbs.Single(thumb => thumb.Name == "MoveThumb").IsEnabled
            && thumbs.Single(thumb => thumb.Name == "ResizeThumb").Visibility != Visibility.Visible, "锁定后禁止移动并隐藏缩放控件");
        _store.Save(_configPath, _workspace);
        var restored = _store.Load(_configPath, out var migration);
        Check(!migration && restored.Zones.Single().Bounds == small.Bounds && restored.Zones.Single().IsLocked, "尺寸和锁定保存后可恢复且不再次自动缩小");
        foreach (var secondary in _monitors.Where(item => item.DeviceName != monitor.DeviceName))
        {
            var moved = new DesktopZone(box.Id, box.Title, secondary.DeviceName, DesktopBoxGeometry.DefaultBounds(secondary, 0),
                iconIdentities: box.IconIdentities);
            service.UpdateBoxes([new DesktopBoxDefinition(moved, secondary, DesktopBoxContentResolver.Resolve(moved, samples))]);
            await Task.Delay(1250);
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            var expected = window.PhysicalBounds;
            var actual = window.ActualPhysicalBounds;
            Check(actual is not null && Math.Abs(actual.Value.Width - expected.Width) <= 1
                && Math.Abs(actual.Value.Height - expected.Height) <= 1
                && Math.Abs(actual.Value.X - expected.X) <= 1 && Math.Abs(actual.Value.Y - expected.Y) <= 1,
                $"切换显示器后收纳框物理位置和尺寸正确（DPI {secondary.DpiScaleX}）");
        }
        service.Dispose();
        Check(!window.IsVisible && window.WindowHandle == IntPtr.Zero, "关闭服务释放桌面收纳框");
        _workspace = new DesktopZoneWorkspace([box]);
        RefreshAll(box.Id);
        _dirty = false;
        SetStatus("小收纳框验证通过：48 项滚动、缩放、锁定、恢复配置、打开事件及退出清理。");
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        SaveImage(this, Path.Combine(output, "boxes-manager.png"));
        File.WriteAllLines(Path.Combine(output, "boxes-result.txt"), report);
        Application.Current.Shutdown(0);

        void Check(bool value, string label)
        {
            if (!value) throw new InvalidOperationException(label);
            report.Add("PASS: " + label);
        }
    }

    private static IEnumerable<T> FindVisual<T>(DependencyObject root) where T : DependencyObject
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            if (child is T match) yield return match;
            foreach (var descendant in FindVisual<T>(child)) yield return descendant;
        }
    }

    private static void SaveImage(FrameworkElement element, string path)
    {
        element.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(element.ActualWidth), (int)Math.Ceiling(element.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(element);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }
}
