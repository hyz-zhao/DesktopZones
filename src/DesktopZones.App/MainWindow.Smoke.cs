using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DesktopZones.Core.Zones;
using DesktopZones.Shell;

namespace DesktopZones.App;

public partial class MainWindow
{
    private static string SmokeConfigFileName()
    {
        var args = Environment.GetCommandLineArgs();
        if (args.Contains("--smoke-layout-transfer")) return "layout-transfer-zones.json";
        if (args.Contains("--smoke-recovery")) return "recovery-zones.json";
        if (args.Contains("--smoke-refresh")) return "refresh-zones.json";
        return args.Contains("--smoke-resident") ? "resident-zones.json" : "zones.json";
    }

    /// <summary>
    /// 独立冒烟入口：配置写入程序目录下 smoke-output；测试窗口使用演示图标，不调用 Shell 写入。
    /// </summary>
    private async Task RunSmokeTestAsync()
    {
        var report = new List<string>();
        var output = Path.GetDirectoryName(_configPath)!;
        var args = Environment.GetCommandLineArgs();
        var resident = args.Contains("--smoke-resident");
        var refresh = args.Contains("--smoke-refresh");
        var recovery = args.Contains("--smoke-recovery");
        var transfer = args.Contains("--smoke-layout-transfer");
        var file = transfer ? "layout-transfer-result.txt" : recovery ? "recovery-result.txt" : refresh ? "refresh-result.txt" : resident ? "resident-result.txt" : "result.txt";
        Directory.CreateDirectory(output);
        try
        {
            Check(!ApplyDesktopButton.IsEnabled && !RestoreDesktopButton.IsEnabled, "自动冒烟禁止真实位置写入入口");
            if (transfer)
            {
                await RunLayoutTransferSmokeAsync(output, report);
                File.WriteAllLines(Path.Combine(output, file), report);
                Application.Current.Shutdown(0);
                return;
            }
            if (recovery)
            {
                await RunRecoverySmokeAsync(output, report);
                File.WriteAllLines(Path.Combine(output, "recovery-result.txt"), report);
                Application.Current.Shutdown(0);
                return;
            }
            if (refresh)
            {
                await RunRefreshSmokeAsync(output, report);
                File.WriteAllLines(Path.Combine(output, "refresh-result.txt"), report);
                Application.Current.Shutdown(0);
                return;
            }
            if (resident)
            {
                await RunResidentSmokeAsync(output, report);
                return;
            }
            if (Environment.GetCommandLineArgs().Contains("--smoke-boxes"))
            {
                await RunBoxesSmokeAsync(output, report);
                return;
            }
            if (!_demo)
            {
                Check(_snapshot.DesktopWindowHandle != 0 && _snapshot.Icons.Count > 0, "真实桌面只读扫描");
                Check(_plan is not null, "真实显示器与 Shell 图标间距的预览计算");
                Check(CreateVisuals().Length == 2, "真实显示器区域视觉模型转换");
                report.Add($"PASS: {_snapshot.Icons.Count} icons, {_monitors.Count} monitors, no Shell writes");
                var capabilities = await RunShellAsync(() => new ShellDesktopSnapshotReader().ReadVisibilityCapabilities());
                var flags = capabilities.FolderFlags is { } value ? $"0x{value:X8}" : "unknown";
                report.Add($"PASS: read-only visibility probe: FolderFlags={flags}, FWF_NOICONS={capabilities.NoIconsFlagSet?.ToString() ?? "unknown"}, "
                    + $"IShellFolderView=0x{capabilities.ShellFolderViewResult:X8}, IFolderFilterSite=0x{capabilities.FolderFilterSiteResult:X8}");
                File.WriteAllLines(Path.Combine(output, "read-only-result.txt"), report);
                Application.Current.Shutdown(0);
                return;
            }

            Check(_snapshot.Icons.Count == 12 && _workspace.Zones.Count == 2, "启动、演示图标、默认区域");
            NewZone_Click(this, new RoutedEventArgs());
            var id = RequireZone().Id;
            Check(_workspace.Zones.Count == 3, "新建区域");
            ZoneTitle.Text = "测试区域";
            ZoneX.Text = "10";
            ZoneY.Text = "12";
            ZoneWidth.Text = "35";
            ZoneHeight.Text = "50";
            Apply_Click(this, new RoutedEventArgs());
            Check(_workspace.GetZone(id).Title == "测试区域", "编辑区域名称和坐标");
            var rows = ((IEnumerable<IconRow>)IconGrid.ItemsSource).Take(3).ToArray();
            foreach (var row in rows)
            {
                IconGrid.SelectedItems.Add(row);
            }

            Assign_Click(this, new RoutedEventArgs());
            Check(_workspace.GetZone(id).IconIdentities.Count == 3, "多选分配、跨区唯一归属");
            Check(CreateBoxes().Sum(box => box.Items.Count) == 12, "收纳框内容保留全部演示图标");
            SearchBox.Text = "需求";
            Check(((IEnumerable<IconRow>)IconGrid.ItemsSource).Count() == 1, "名称搜索");
            SearchBox.Text = "";
            var selected = ((IEnumerable<IconRow>)IconGrid.ItemsSource).First(row => row.Identity == rows[1].Identity);
            IconGrid.SelectedItem = selected;
            Up_Click(this, new RoutedEventArgs());
            Check(_workspace.GetZone(id).IconIdentities[0] == rows[1].Identity, "手动顺序上移");
            Undo_Click(this, new RoutedEventArgs());
            Check(_workspace.GetZone(id).IconIdentities[0] == rows[0].Identity, "撤销编辑");

            var original = _workspace.GetZone(id);
            _dragOriginal = original;
            _dragBefore = _workspace.Zones.ToArray();
            _dragResize = false;
            UpdateDrag(0.05, 0.04);
            FinishDrag();
            Check(_workspace.GetZone(id).Bounds.X > original.Bounds.X, "预览拖动提交");
            _dragOriginal = _workspace.GetZone(id);
            _dragBefore = _workspace.Zones.ToArray();
            _dragResize = true;
            UpdateDrag(0.1, 0.05);
            FinishDrag();
            Check(_workspace.GetZone(id).Bounds.Width > original.Bounds.Width, "预览缩放提交");
            var beforeCancel = _workspace.GetZone(id).Bounds;
            _dragOriginal = _workspace.GetZone(id);
            _dragBefore = _workspace.Zones.ToArray();
            _dragResize = false;
            UpdateDrag(0.03, 0.03);
            CancelDrag();
            Check(_workspace.GetZone(id).Bounds == beforeCancel, "取消拖动恢复");
            LockBox.IsChecked = true;
            Apply_Click(this, new RoutedEventArgs());
            Check(_workspace.GetZone(id).IsLocked, "区域锁定");
            SaveConfiguration();
            var restored = _store.Load(_configPath);
            Check(restored.Zones.Count == 3 && restored.GetZone(id).IsLocked
                && restored.GetZone(id).IconIdentities.Count == 3, "保存后重载全部配置");
            IconGrid.SelectedItem = ((IEnumerable<IconRow>)IconGrid.ItemsSource).First(row => row.Identity == rows[0].Identity);
            Unassign_Click(this, new RoutedEventArgs());
            Check(_workspace.FindZoneIdForIcon(rows[0].Identity) is null, "移出区域");
            OnlyUngrouped.IsChecked = true;
            RefreshIconRows();
            Check(((IEnumerable<IconRow>)IconGrid.ItemsSource).Count() == 1, "仅未分组过滤");
            OnlyUngrouped.IsChecked = false;
            Undo_Click(this, new RoutedEventArgs());
            Check(_workspace.FindZoneIdForIcon(rows[0].Identity) == id, "撤销移出区域");
            await RunIconPickerSmokeAsync(output, report);
            // 截图恢复干净的初始演示，避免流程测试刻意制造的区域重叠干扰视觉检查。
            _workspace = new DesktopZoneWorkspace();
            CreateInitialZones();
            for (var index = 0; index < _snapshot.Icons.Count; index++)
            {
                _workspace.AssignIcon(_workspace.Zones[index % _workspace.Zones.Count].Id,
                    Core.Desktop.DesktopIconIdentityResolver.Resolve(_snapshot.Icons[index]));
            }

            _dirty = false;
            RefreshAll("work");
            Check(CreateBoxes().Sum(box => box.Items.Count) == 12, "小框尺寸不限制内容归属数量");
            SetStatus("自动冒烟验证通过 · 演示模式 · 未执行任何真实桌面图标写入。");
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            UpdateLayout();
            var bitmap = new RenderTargetBitmap((int)ActualWidth, (int)ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(this);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var stream = File.Create(Path.Combine(output, "preview.png")))
            {
                encoder.Save(stream);
            }

            report.Add("PASS: WPF window rendered to preview.png");
            File.WriteAllLines(Path.Combine(output, "result.txt"), report);
            Application.Current.Shutdown(0);
        }
        catch (Exception exception)
        {
            report.Add("FAIL: " + exception);
            File.WriteAllLines(Path.Combine(output, file), report);
            Application.Current.Shutdown(1);
        }

        void Check(bool condition, string name)
        {
            if (!condition)
            {
                throw new InvalidOperationException(name + " 验证失败。状态：" + StatusText.Text);
            }

            report.Add("PASS: " + name);
        }
    }
}
