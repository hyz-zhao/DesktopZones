using System.IO;
using System.Windows;
using DesktopZones.Core.Zones;
using DesktopZones.Infrastructure.Configuration;
using Microsoft.Win32;

namespace DesktopZones.App;

public partial class MainWindow
{
    private const string LayoutFileFilter = "DesktopZones 布局 (*.json)|*.json";
    private bool _layoutDialogOpen;
    private string BeforeImportPath => Path.ChangeExtension(_configPath, "before-import.json");

    private void ExportLayout_Click(object sender, RoutedEventArgs e) => Guard(() =>
    {
        var dialog = new SaveFileDialog
        {
            Title = "导出布局（可能包含本机图标路径）",
            FileName = "DesktopZones-layout.json",
            Filter = LayoutFileFilter,
            DefaultExt = ".json",
            AddExtension = true,
            OverwritePrompt = true,
        };
        if (WithLayoutDialog(() => dialog.ShowDialog(this) == true)) ExportLayout(dialog.FileName);
    });

    private void ImportLayout_Click(object sender, RoutedEventArgs e) => Guard(() =>
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择要导入的 DesktopZones 布局",
            Filter = LayoutFileFilter,
            CheckFileExists = true,
            Multiselect = false,
        };
        var imported = WithLayoutDialog(() => dialog.ShowDialog(this) == true
            ? ReadLayoutForConfirmation(dialog.FileName, message => MessageBox.Show(this, message, "替换当前布局",
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes)
            : null);
        if (imported is not null) ApplyImportedLayout(imported);
    });

    private T WithLayoutDialog<T>(Func<T> show)
    {
        EnsureSavedEditAvailable();
        CancelDrag();
        _layoutDialogOpen = true;
        try { return show(); }
        finally { _layoutDialogOpen = false; }
    }

    private void ExportLayout(string path)
    {
        EnsureSavedEditAvailable();
        ZoneLayoutTransfer.Export(path, Path.GetDirectoryName(_configPath)!, _workspace);
        SetStatus($"布局已导出到 {path}。JSON 可能包含本机图标路径，请勿公开分享。");
    }

    private DesktopZoneWorkspace? ReadLayoutForConfirmation(string path, Func<string, bool> confirm)
    {
        var imported = ZoneLayoutTransfer.ReadImport(path);
        var entries = imported.Zones.Sum(zone => zone.IconIdentities.Count);
        var unavailable = imported.Zones.Sum(zone => DesktopBoxContentResolver.Resolve(zone, _snapshot.Icons).Count(entry => entry.Problem is not null));
        var offline = imported.Zones.Count(zone => !_monitors.Any(monitor => SameDisplay(monitor.DeviceName, zone.MonitorId)));
        var message = $"导入 {imported.Zones.Count} 个区域、{entries} 个图标入口，将替换当前 {_workspace.Zones.Count} 个区域。"
            + (unavailable > 0 ? $"\n{unavailable} 个入口在当前桌面无法匹配，会保留为占位。" : "")
            + (offline > 0 ? $"\n{offline} 个区域的原屏离线，可见的框将在主屏临时显示。" : "")
            + "\n\n导入前会备份当前已应用的布局，导入后可撤销。不会移动或删除任何文件，也不会更改原桌面图标。\n\n确认导入？";
        return confirm(message) ? imported : null;
    }

    private void ApplyImportedLayout(DesktopZoneWorkspace imported)
    {
        EnsureSavedEditAvailable();
        CancelDrag();
        var before = _workspace.Zones.ToArray();
        // 单独备份内存中的布局（也包含已应用但未保存的编辑），不会被之后正常保存所轮换的 .bak 覆盖。
        _store.Save(BeforeImportPath, _workspace, keepBackup: false);
        CommitWorkspace(before, imported, SelectedZone?.Id);
        _needsDefaultZones = false;
        SetStatus($"已导入并保存 {imported.Zones.Count} 个区域。可撤销；上次导入前的布局备份：{BeforeImportPath}");
    }
}
