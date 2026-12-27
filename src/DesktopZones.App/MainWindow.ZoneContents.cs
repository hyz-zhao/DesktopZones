using System.Windows;
using System.Windows.Controls;
using DesktopZones.Core.Desktop;
using DesktopZones.Core.Zones;

namespace DesktopZones.App;

public partial class MainWindow
{
    private IconPickerWindow? _iconPicker;

    private void LoadZoneContents(DesktopZone? zone)
    {
        var previous = ZoneContentsList.SelectedItem as ZoneContentRow;
        var rows = zone is null ? [] : DesktopBoxContentResolver.Resolve(zone, _snapshot.Icons)
            .Select(entry => new ZoneContentRow(zone.Id, entry, !_loadFailed)).ToArray();
        AddIconsButton.IsEnabled = zone is not null && !_loadFailed;
        CurrentZoneTitle.Text = zone?.Title ?? "请选择一个区域";
        CurrentZoneCount.Text = zone is not null ? $"当前区域 · {rows.Length} 项" : "先在左侧选择或新建区域";
        ZoneContentsList.ItemsSource = rows;
        if (previous is not null && previous.ZoneId == zone?.Id)
            ZoneContentsList.SelectedItem = rows.FirstOrDefault(row => row.Entry.Identity == previous.Entry.Identity);
        EmptyZoneText.Text = zone is not null ? "这个区域还没有图标。点击「＋ 添加图标」开始收纳。" : "请选择或新建一个区域。";
        EmptyZoneText.Visibility = rows.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateZoneOrderControls();
    }

    private void AddIcons_Click(object sender, RoutedEventArgs e) => Guard(() =>
    {
        if (_iconPicker is not null) return;
        EnsureSavedEditAvailable();
        var zone = RequireZone();
        var catalog = new DesktopIconPickerCatalog(_snapshot.Icons, _workspace, zone.Id);
        _iconPicker = new IconPickerWindow(zone.Title, catalog, entries => AddPickedIcons(zone.Id, entries)) { Owner = this };
        try
        {
            _iconPicker.ShowDialog();
        }
        finally
        {
            _iconPicker = null;
        }
    });

    private string? AddPickedIcons(string zoneId, IReadOnlyList<DesktopIconPickerEntry> entries)
    {
        try
        {
            var zone = _workspace.GetZone(zoneId);
            var eligible = new DesktopIconPickerCatalog(_snapshot.Icons, _workspace, zoneId).Items
                .Where(item => item.CanAdd).ToDictionary(item => item.Identity, StringComparer.Ordinal);
            if (entries.Any(entry => !eligible.TryGetValue(entry.Identity, out var current) || entry.OwnerId != current.OwnerId))
            {
                return "图标或归属已变化，未添加。请关闭后重新打开选择窗口。";
            }

            CommitSavedEdit(zoneId, workspace =>
            {
                foreach (var entry in entries) workspace.AssignIcon(zoneId, entry.Identity);
                return true;
            });
            var moved = entries.Count(entry => entry.Status == DesktopIconPickerStatus.InAnotherZone);
            var transfer = moved > 0 ? $"（含从其他区域移入的 {moved} 项）" : "";
            SetStatus($"已向「{zone.Title}」添加 {entries.Count} 项{transfer}并保存。可撤销；原文件位置不变。");
            return null;
        }
        catch (Exception exception) when (IsExpected(exception))
        {
            return "未能添加，原归属不变。" + exception.Message;
        }
    }

    private void OpenZoneEntry_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is ZoneContentRow row) Box_ItemInvoked(row.ZoneId, row.Entry);
    }

    private void LocateZoneEntry_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is ZoneContentRow row) Box_ItemLocationRequested(row.ZoneId, row.Entry);
    }

    private void RemoveZoneEntry_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is ZoneContentRow { CanRemove: true } row) Box_ItemRemovalRequested(row.ZoneId, row.Entry);
    }

    private void ZoneContentsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_ready) UpdateZoneOrderControls();
    }

    private void UpdateZoneOrderControls()
    {
        var zone = SelectedZone;
        var index = ZoneContentsList.SelectedIndex;
        var manual = zone?.Layout.SortMode == DesktopZoneSortMode.Manual;
        var canMove = manual && !_loadFailed && index >= 0;
        MoveEntryUpButton.IsEnabled = canMove && index > 0;
        MoveEntryDownButton.IsEnabled = canMove && index + 1 < ZoneContentsList.Items.Count;
        ZoneOrderHint.Text = zone?.Layout.SortMode switch
        {
            DesktopZoneSortMode.Manual => "选中一项后上移或下移，也可在桌面框内拖动排序。",
            DesktopZoneSortMode.DisplayName => "当前按名称排序。可在右侧切换到「手动顺序」并更新设置。",
            DesktopZoneSortMode.Kind => "当前按类型排序。可在右侧切换到「手动顺序」并更新设置。",
            _ => "",
        };
    }

    private void MoveEntryUp_Click(object sender, RoutedEventArgs e) => MoveSelectedZoneEntry(-1);
    private void MoveEntryDown_Click(object sender, RoutedEventArgs e) => MoveSelectedZoneEntry(1);

    private void MoveSelectedZoneEntry(int direction) => Guard(() =>
    {
        if (ZoneContentsList.SelectedItem is not ZoneContentRow row || row.ZoneId != SelectedZone?.Id) return;
        if (MoveIconByStep(RequireZone(), row.Entry.Identity, direction) && ZoneContentsList.SelectedItem is { } selection)
            ZoneContentsList.ScrollIntoView(selection);
    });

    private bool MoveIconByStep(DesktopZone zone, string identity, int direction)
    {
        if (zone.Layout.SortMode != DesktopZoneSortMode.Manual)
            throw new InvalidOperationException("请在区域设置中切换为「手动顺序」后再调整图标顺序。");

        var index = zone.IconIdentities.ToList().IndexOf(identity);
        var neighbor = index + direction;
        return index >= 0 && neighbor >= 0 && neighbor < zone.IconIdentities.Count
            && SaveIconOrder(zone.Id, identity, zone.IconIdentities[neighbor], insertAfter: direction > 0);
    }

    private bool SaveIconOrder(string zoneId, string identity, string anchorIdentity, bool insertAfter)
    {
        if (!CommitSavedEdit(zoneId, workspace => workspace.MoveIconWithinZone(zoneId, identity, anchorIdentity, insertAfter))) return false;
        ReportBoxFeedback(zoneId, "图标顺序已保存", "图标顺序已保存，可撤销。原桌面图标和文件保持不变。");
        return true;
    }

    private sealed record ZoneContentRow(string ZoneId, DesktopBoxEntry Entry, bool CanRemove)
    {
        public DesktopIcon? Icon => Entry.Icon;
        public string Name => Entry.DisplayName;
        public bool CanOpen => Entry.CanOpen;
        public bool CanLocate => Entry.LocationPath is not null;
        public string Description => Icon is not null ? $"{DesktopIconLabels.Kind(Icon.Kind)} · {DesktopIconLabels.Location(Icon)}"
            : Entry.Problem ?? "图标不可用";
        public string Detail => Icon is not null ? $"{Name}\n{DesktopIconLabels.Source(Icon)}" : $"{Description}\n{Entry.Identity}";
    }
}
