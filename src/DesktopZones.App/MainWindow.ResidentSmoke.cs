using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using DesktopZones.Core.Desktop;
using DesktopZones.Core.Zones;
using DesktopZones.Desktop;

namespace DesktopZones.App;

public partial class MainWindow
{
    private async Task RunResidentSmokeAsync(string output, List<string> report)
    {
        // 标准测试用例不写入真实桌面、不读取用户配置、不打开外部入口。
        var fixtures = Path.Combine(output, "resident-fixtures");
        var folderPath = Path.Combine(fixtures, "测试资料");
        var shortcutPath = Path.Combine(fixtures, "测试快捷方式.lnk");
        Directory.CreateDirectory(folderPath);
        const string marker = "placeholder; never launched";
        File.WriteAllText(shortcutPath, marker);
        var folderAttributes = File.GetAttributes(folderPath);
        var shortcutAttributes = File.GetAttributes(shortcutPath);
        var folder = new DesktopIcon(0, "测试资料", folderPath, folderPath, null, DesktopIconKind.Folder, default);
        var shortcut = new DesktopIcon(1, "测试快捷方式", shortcutPath, shortcutPath, null, DesktopIconKind.Shortcut, default);
        var folderId = DesktopIconIdentityResolver.Resolve(folder);
        var shortcutId = DesktopIconIdentityResolver.Resolve(shortcut);
        _snapshot = _snapshot with { Icons = [folder, shortcut], ItemCount = 2 };
        _workspace = new DesktopZoneWorkspace();
        CreateInitialZones();
        _workspace.AssignIcon("work", shortcutId);
        RefreshAll("daily");
        SaveConfiguration();
        ToggleBoxes();
        StartTray();
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);

        var service = _boxes!;
        var target = service.Windows.Single(window => window.Definition.Zone.Id == "daily");
        Close();
        Check(_tray is not null && !_closed && !IsVisible && service.IsAttached && target.IsVisible,
            "关闭管理窗口仅隐藏，托盘和桌面框继续运行");

        var drop = new DesktopBoxFilesDroppedEventArgs("daily", [folderPath, shortcutPath, Path.Combine(fixtures, "不在桌面.txt")]);
        Box_FilesDropped(service, drop);
        Check(drop.Accepted && target.ItemCount == 2 && StatusText.Text.Contains("跳过 1 项"), "匹配的拖放批量归区，跳过非桌面项目");
        var stored = _store.Load(_configPath);
        Check(stored.GetZone("daily").IconIdentities.SequenceEqual([folderId, shortcutId])
            && stored.GetZone("work").IconIdentities.Count == 0 && !_dirty, "落盘后可恢复归区并保持跨框唯一");

        var reorder = new DesktopBoxItemPlacementEventArgs("daily", "daily", folderId, shortcutId, insertAfter: true);
        Box_ItemPlacementRequested(service, reorder);
        Check(target.Definition.Items.Select(entry => entry.Identity).SequenceEqual([shortcutId, folderId])
            && _store.Load(_configPath).GetZone("daily").IconIdentities.SequenceEqual([shortcutId, folderId]) && !_dirty,
            "管理窗口隐藏时，收纳框顺序立即刷新并自动保存");
        var reorderedUndoCount = _undo.Count;
        Box_ItemPlacementRequested(service, reorder);
        Check(_undo.Count == reorderedUndoCount, "拖到原位置不创建额外撤销记录");
        Undo_Click(this, new RoutedEventArgs());
        Check(target.Definition.Items[0].Identity == folderId && _store.Load(_configPath).GetZone("daily").IconIdentities[0] == folderId,
            "撤销收纳框排序会刷新框且写回配置");

        var transfer = new DesktopBoxItemPlacementEventArgs("daily", "work", folderId, null, insertAfter: false);
        Box_ItemPlacementRequested(service, transfer);
        Check(target.ItemCount == 1 && service.Windows.Single(window => window.Definition.Zone.Id == "work").ItemCount == 1
            && _store.Load(_configPath).FindZoneIdForIcon(folderId) == "work", "跨框移动时同时更新源框、目标框与磁盘归属");
        Undo_Click(this, new RoutedEventArgs());
        Check(target.ItemCount == 2 && _store.Load(_configPath).GetZone("daily").IconIdentities.SequenceEqual([folderId, shortcutId]),
            "跨框移动可以一步撤销并恢复原归属与顺序");

        var undoCount = _undo.Count;
        var repeat = new DesktopBoxFilesDroppedEventArgs("daily", [folderPath, folderPath]);
        Box_FilesDropped(service, repeat);
        Check(repeat.Accepted && target.ItemCount == 2 && _undo.Count == undoCount, "重复拖入不会添加重复入口或创建空撤销记录");

        using (File.Open(_configPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Box_ItemPlacementRequested(service, reorder);
            Check(target.Definition.Items[0].Identity == folderId && _store.Load(_configPath).GetZone("daily").IconIdentities[0] == folderId
                && _undo.Count == undoCount && StatusText.Text.Contains("原顺序不变"), "保存失败时收纳框排序不变且可重试");
            Box_ItemPlacementRequested(service, transfer);
            Check(target.ItemCount == 2 && _store.Load(_configPath).FindZoneIdForIcon(folderId) == "daily"
                && _workspace.FindZoneIdForIcon(folderId) == "daily" && StatusText.Text.Contains("原归属不变"), "保存失败时跨框拖动不丢失入口");
            var blocked = new DesktopBoxFilesDroppedEventArgs("work", [shortcutPath]);
            Box_FilesDropped(service, blocked);
            Check(!blocked.Accepted && _workspace.FindZoneIdForIcon(shortcutId) == "daily"
                && _store.Load(_configPath).FindZoneIdForIcon(shortcutId) == "daily" && target.ItemCount == 2,
                "文件锁阻止保存时，不变更内存、磁盘及框内入口");
        }

        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        target.UpdateLayout();
        var item = FindVisual<Button>(target).First(button => button.Style == target.FindResource("ItemButton"));
        var menu = item.ContextMenu;
        menu.PlacementTarget = item;
        var commands = menu.Items.OfType<MenuItem>().ToArray();
        var open = commands.Single(command => Equals(command.Header, "打开"));
        open.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Check(StatusText.Text == "演示入口：测试资料", "管理窗口隐藏时，框内菜单仍能触发打开事件");
        var locate = commands.Single(command => Equals(command.Header, "打开所在位置"));
        locate.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Check(StatusText.Text == "演示定位：测试资料" && target.ItemCount == 2, "可从框内右键请求定位原项目，不改布局或执行演示文件");
        var remove = commands.Single(command => Equals(command.Header, "移出收纳框"));
        remove.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Check(target.ItemCount == 1 && _store.Load(_configPath).GetZone("daily").IconIdentities.SequenceEqual([shortcutId]),
            "右键移出入口后自动保存");
        Check(Directory.Exists(folderPath) && File.ReadAllText(shortcutPath) == marker
            && File.GetAttributes(folderPath) == folderAttributes && File.GetAttributes(shortcutPath) == shortcutAttributes,
            "不会移动、隐藏或删除源项目");

        ShowManager();
        Check(IsVisible && _boxes == service && target.IsVisible, "重开管理窗口时复用现有收纳框");
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        var locateInManager = FindVisual<Button>(ZoneContentsList).Single(button => Equals(button.Content, "所在位置"));
        locateInManager.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(StatusText.Text == "演示定位：测试快捷方式", "区域内容中的定位按钮使用同一条定位路径");
        Close();
        ToggleBoxesFromTray();
        Check(!IsVisible && !BoxesRequested && service.Windows.Count == 0 && !target.IsVisible, "可在管理窗口隐藏时通过托盘隐藏收纳框");
        ToggleBoxesFromTray();
        Check(!IsVisible && _boxes is { IsAttached: true }, "托盘重新显示收纳框不必打开管理窗口");

        var finalWindows = _boxes!.Windows;
        RequestExit();
        Check(_closed && _tray is null && _boxes is null && finalWindows.All(window => window.WindowHandle == IntPtr.Zero),
            "托盘退出真正关闭窗口，释放收纳框和托盘图标");
        File.WriteAllLines(Path.Combine(output, "resident-result.txt"), report);

        void Check(bool condition, string label)
        {
            if (!condition) throw new InvalidOperationException(label + " 验证失败。状态：" + StatusText.Text);
            report.Add("PASS: " + label);
        }
    }
}
