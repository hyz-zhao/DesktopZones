using System.Windows;
using DesktopZones.Core.Desktop;
using DesktopZones.Core.Zones;

namespace DesktopZones.App;

public partial class MainWindow
{
    private IconPickerWindow? _iconPicker;

    private void LoadZoneContents(DesktopZone? zone)
    {
        var rows = zone is null ? [] : DesktopBoxContentResolver.Resolve(zone, _snapshot.Icons)
            .Select(entry => new ZoneContentRow(zone.Id, entry, !_loadFailed)).ToArray();
        AddIconsButton.IsEnabled = zone is not null && !_loadFailed;
        CurrentZoneTitle.Text = zone?.Title ?? "请选择一个区域";
        CurrentZoneCount.Text = zone is not null ? $"当前区域 · {rows.Length} 项" : "先在左侧选择或新建区域";
        ZoneContentsList.ItemsSource = rows;
        EmptyZoneText.Text = zone is not null ? "这个区域还没有图标。点击「＋ 添加图标」开始收纳。" : "请选择或新建一个区域。";
        EmptyZoneText.Visibility = rows.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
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

    private void RemoveZoneEntry_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is ZoneContentRow { CanRemove: true } row) Box_ItemRemovalRequested(row.ZoneId, row.Entry);
    }

    private sealed record ZoneContentRow(string ZoneId, DesktopBoxEntry Entry, bool CanRemove)
    {
        public DesktopIcon? Icon => Entry.Icon;
        public string Name => Entry.DisplayName;
        public bool CanOpen => Entry.CanOpen;
        public string Description => Icon is not null ? $"{DesktopIconLabels.Kind(Icon.Kind)} · {DesktopIconLabels.Location(Icon)}"
            : Entry.Problem ?? "图标不可用";
        public string Detail => Icon is not null ? $"{Name}\n{DesktopIconLabels.Source(Icon)}" : $"{Description}\n{Entry.Identity}";
    }
}
