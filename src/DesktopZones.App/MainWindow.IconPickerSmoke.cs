using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using DesktopZones.Core.Desktop;
using DesktopZones.Core.Zones;

namespace DesktopZones.App;

public partial class MainWindow
{
    private async Task RunIconPickerSmokeAsync(string output, List<string> report)
    {
        var originalSnapshot = _snapshot;
        var personal = Path.Combine(output, "picker-fixtures", "个人桌面", "项目资料");
        var shared = Path.Combine(output, "picker-fixtures", "公共桌面", "项目资料");
        var shortcut = Path.Combine(output, "picker-fixtures", "公共桌面", "Orca Workspace.lnk");
        Directory.CreateDirectory(personal);
        Directory.CreateDirectory(shared);
        var samples = new[]
        {
            new DesktopIcon(0, "项目资料", personal, personal, null, DesktopIconKind.Folder, default),
            new DesktopIcon(1, "项目资料", shared, shared, null, DesktopIconKind.Folder, default),
            new DesktopIcon(2, "浏览器", shortcut, shortcut, null, DesktopIconKind.Shortcut, default),
            new DesktopIcon(3, "需求文档", "demo:picker-doc", null, null, DesktopIconKind.File, default),
            new DesktopIcon(4, "截图工具", "demo:picker-tool", null, null, DesktopIconKind.Shortcut, default),
        };
        var ids = samples.Select(DesktopIconIdentityResolver.Resolve).ToArray();
        _snapshot = _snapshot with { Icons = samples, ItemCount = samples.Length };
        _workspace = new DesktopZoneWorkspace();
        _undo.Clear();
        CreateInitialZones();
        _workspace.AssignIcon("work", ids[1]);
        _workspace.AssignIcon("daily", ids[2]);
        RefreshAll("work");
        SaveConfiguration();
        Check(ZoneContentsList.Items.Count == 1 && AddIconsButton.IsEnabled, "默认查看当前区域内容，并可直接打开添加窗口");

        DrivePicker(picker =>
        {
            Check(FocusManager.GetFocusedElement(picker) == picker.SearchInput && picker.TargetText.Text.Contains("工作与学习"),
                "打开选择窗口即聚焦搜索，并明确显示目标区域");
            picker.SearchInput.Text = "项目";
            picker.KindFilter.SelectedIndex = 1; // 文件夹
            var folders = ItemCheckBoxes(picker);
            Check(picker.ResultList.Items.Count == 2 && folders.Length == 2 && folders.Count(checkBox => checkBox.IsEnabled) == 1,
                "筛选文件夹后可区分同名项目，已在当前区域的不可重复添加");
            var captions = FindVisual<TextBlock>(picker.ResultList).Select(text => text.Text).ToArray();
            Check(captions.Contains("个人桌面") && captions.Contains("公共桌面"), "同名图标无需检查完整路径即可看到来源");
            folders.Single(checkBox => checkBox.IsEnabled).SetCurrentValue(ToggleButton.IsCheckedProperty, true);
            picker.DialogResult = false;
        });
        Check(_workspace.FindZoneIdForIcon(ids[0]) is null && _store.Load(_configPath).FindZoneIdForIcon(ids[0]) is null,
            "勾选后取消不改变内存或磁盘归属");

        DrivePicker(picker =>
        {
            picker.SearchInput.Text = "项目";
            ItemCheckBoxes(picker).Single(checkBox => checkBox.IsEnabled).SetCurrentValue(ToggleButton.IsCheckedProperty, true);
            picker.KindFilter.SelectedIndex = 2; // 快捷方式
            picker.SearchInput.Text = "oRcA .lnk";
            var choice = ItemCheckBoxes(picker).Single();
            var label = AutomationProperties.GetName(choice);
            Check(label.Contains("浏览器") && label.Contains("常用与灵感"), "按原文件名找到快捷方式并显示旧归属");
            choice.SetCurrentValue(ToggleButton.IsCheckedProperty, true);
            Check(picker.SelectionText.Text == "已勾选 2 项 · 1 项不在当前筛选中" && picker.TransferText.Text.Contains("1 项将从其他区域移入"),
                "切换搜索和类型不会清掉之前的勾选，提交前提示转区数量");
            Check(_workspace.FindZoneIdForIcon(ids[2]) == "daily", "确认前不迁移已有图标");

            picker.SearchInput.Clear();
            picker.KindFilter.SelectedIndex = 0;
            SaveImage(picker, Path.Combine(output, "icon-picker.png"));
            using (File.Open(_configPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Click(picker.ConfirmButton);
                Check(picker.IsVisible && picker.ConfirmButton.IsEnabled && picker.ErrorText.Visibility == Visibility.Visible
                    && ZoneContentsList.Items.Count == 1 && _store.Load(_configPath).FindZoneIdForIcon(ids[2]) == "daily",
                    "保存失败保留勾选，区域和配置没有部分更新");
            }
            Click(picker.ConfirmButton);
            Check(!picker.IsVisible, "成功确认后关闭选择窗口");
        });
        var stored = _store.Load(_configPath);
        Check(!_dirty && ZoneContentsList.Items.Count == 3 && stored.GetZone("daily").IconIdentities.Count == 0
            && stored.GetZone("work").IconIdentities.SequenceEqual([ids[1], ids[0], ids[2]])
            && CreateBoxes().Single(box => box.Zone.Id == "work").Items.Count == 3,
            "批量添加立刻刷新区域和框的内容，并自动保存唯一归属");

        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        SaveImage(this, Path.Combine(output, "zone-contents.png"));
        ZoneContentsList.SelectedIndex = 0;
        Check(!MoveEntryUpButton.IsEnabled && MoveEntryDownButton.IsEnabled, "区域内容页自动禁用无法上移的按钮");
        Click(MoveEntryDownButton);
        Check(ZoneContentsList.SelectedItem is ZoneContentRow moved && moved.Entry.Identity == ids[1]
            && ZoneContentsList.SelectedIndex == 1 && _store.Load(_configPath).GetZone("work").IconIdentities.SequenceEqual([ids[0], ids[1], ids[2]]),
            "区域内容页下移一项并自动保存，保留当前选中图标");
        Click(MoveEntryUpButton);
        Check(ZoneContentsList.SelectedIndex == 0 && _store.Load(_configPath).GetZone("work").IconIdentities.SequenceEqual([ids[1], ids[0], ids[2]]),
            "区域内容页上移一项并自动保存");
        Click(UndoButton);
        Click(UndoButton);
        Check(_store.Load(_configPath).GetZone("work").IconIdentities.SequenceEqual([ids[1], ids[0], ids[2]]), "管理页调整顺序后可逐次撤销并保存");
        var manual = _workspace.GetZone("work");
        ReplaceZone(manual.WithLayout(new DesktopZoneLayoutOptions(sortMode: DesktopZoneSortMode.DisplayName)));
        RefreshAll("work");
        Check(!MoveEntryUpButton.IsEnabled && !MoveEntryDownButton.IsEnabled && ZoneOrderHint.Text.Contains("按名称排序"),
            "自动排序时明确提示切换到手动顺序，不允许微调");
        ReplaceZone(manual);
        RefreshAll("work");
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        var remove = FindVisual<Button>(ZoneContentsList).Single(button => Equals(button.Content, "移出")
            && button.DataContext is ZoneContentRow row && row.Entry.Identity == ids[0]);
        Click(remove);
        Check(ZoneContentsList.Items.Count == 2 && _store.Load(_configPath).FindZoneIdForIcon(ids[0]) is null && Directory.Exists(personal),
            "区域内容页可直接移出入口并保存，不删除原始文件夹");
        Click(UndoButton);
        Check(ZoneContentsList.Items.Count == 3 && _store.Load(_configPath).FindZoneIdForIcon(ids[0]) == "work", "撤销移出会立即保存");
        Click(UndoButton);
        stored = _store.Load(_configPath);
        Check(ZoneContentsList.Items.Count == 1 && stored.FindZoneIdForIcon(ids[0]) is null && stored.FindZoneIdForIcon(ids[2]) == "daily",
            "一次撤销恢复整批来源区域，并写回磁盘");
        _snapshot = originalSnapshot;

        void DrivePicker(Action<IconPickerWindow> drive)
        {
            Exception? failure = null;
            var ran = false;
            var operation = Dispatcher.InvokeAsync(() =>
            {
                ran = true;
                var picker = _iconPicker;
                try
                {
                    if (picker is null) throw new InvalidOperationException("选择窗口未打开。");
                    drive(picker);
                }
                catch (Exception exception)
                {
                    failure = exception;
                }
                finally
                {
                    if (picker is { IsVisible: true }) picker.Close();
                }
            }, DispatcherPriority.ApplicationIdle);
            Click(AddIconsButton);
            if (!ran) operation.Abort();
            if (failure is not null) throw new InvalidOperationException("添加图标窗口验证失败。", failure);
            Check(ran && _iconPicker is null, "选择窗口不阻塞后续管理操作");
        }

        void Check(bool condition, string label)
        {
            if (!condition) throw new InvalidOperationException(label + " 验证失败。状态：" + StatusText.Text);
            report.Add("PASS: " + label);
        }

        static CheckBox[] ItemCheckBoxes(IconPickerWindow picker)
        {
            picker.UpdateLayout();
            return FindVisual<CheckBox>(picker.ResultList).ToArray();
        }

        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }
}
