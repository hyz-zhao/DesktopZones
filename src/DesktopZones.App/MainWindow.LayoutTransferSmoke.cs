using System.IO;
using System.Windows;
using System.Windows.Threading;
using DesktopZones.Core.Desktop;
using DesktopZones.Core.Geometry;
using DesktopZones.Core.Zones;

namespace DesktopZones.App;

public partial class MainWindow
{
    private async Task RunLayoutTransferSmokeAsync(string output, List<string> report)
    {
        var exports = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(output)!, "smoke-layout-exports", Guid.NewGuid().ToString("N"))).FullName;
        var exportPath = Path.Combine(exports, "测试布局.json");
        var initial = _workspace.Zones.ToArray();
        var ids = _snapshot.Icons.Select(DesktopIconIdentityResolver.Resolve).ToArray();
        SaveConfiguration();
        var configBytes = File.ReadAllBytes(_configPath);
        var beforeImportBytes = File.Exists(BeforeImportPath) ? File.ReadAllBytes(BeforeImportPath) : null;

        var exported = new DesktopZone("incoming", "导入测试区", "smoke-offline-monitor", new NormalizedRect(0.1, 0.15, 0.3, 0.35),
            iconIdentities: [ids[2], "path:isolated-missing", ids[0]], isLocked: true);
        _workspace = new DesktopZoneWorkspace([exported]);
        _dirty = true;
        ExportLayout(exportPath);
        var exportBytes = File.ReadAllBytes(exportPath);
        Check(ExportLayoutButton.IsEnabled && ImportLayoutButton.IsEnabled && _dirty && File.ReadAllBytes(_configPath).SequenceEqual(configBytes)
            && _store.Load(exportPath).GetZone(exported.Id).IconIdentities.SequenceEqual(exported.IconIdentities), "导出当前布局与顺序，不改动本机配置或未保存状态");

        _workspace = new DesktopZoneWorkspace(initial);
        Change(() => _workspace.RenameZone("work", "已应用但尚未保存的标题"), "work");
        ToggleBoxes();
        var service = _boxes!;
        var before = _workspace;
        var undoCount = _undo.Count;

        var invalid = Path.Combine(exports, "损坏的布局.json");
        File.WriteAllText(invalid, "{invalid}");
        var promptCalled = false;
        var rejected = false;
        try { WithLayoutDialog(() => ReadLayoutForConfirmation(invalid, _ => { promptCalled = true; return true; })); }
        catch (InvalidDataException) { rejected = true; }
        Check(rejected && !promptCalled && !_layoutDialogOpen && ReferenceEquals(before, _workspace) && BackupIsUnchanged()
            && File.ReadAllBytes(_configPath).SequenceEqual(configBytes), "损坏文件在确认前拒绝，不改变布局与备份");

        var canceled = WithLayoutDialog(() => ReadLayoutForConfirmation(exportPath, message =>
        {
            Check(_layoutDialogOpen && !CanRefreshDesktop && message.Contains("1 个入口在当前桌面无法匹配") && message.Contains("1 个区域的原屏离线"),
                "替换确认提示缺失图标与离线显示器，并暂停后台扫描");
            return false;
        }));
        Check(canceled is null && ReferenceEquals(before, _workspace) && _undo.Count == undoCount && BackupIsUnchanged()
            && File.ReadAllBytes(_configPath).SequenceEqual(configBytes), "取消导入不修改布局、撤销历史或配置文件");

        var candidate = WithLayoutDialog(() => ReadLayoutForConfirmation(exportPath, _ => true))!;
        using (File.Open(_configPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var writeRejected = false;
            try { ApplyImportedLayout(candidate); }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { writeRejected = true; }
            Check(writeRejected && ReferenceEquals(before, _workspace) && _undo.Count == undoCount && _dirty
                && _store.Load(_configPath).GetZone("work").Title == initial[0].Title && service.Windows.All(window => window.Definition.Zone.Id != "incoming"),
                "写配置失败时不切换可见区域，已应用的编辑仍在原处");
        }

        ApplyImportedLayout(candidate);
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        var box = service.Windows.Single();
        var saved = _store.Load(_configPath).GetZone(exported.Id);
        Check(!_dirty && _undo.Count == undoCount + 1 && box.Placement.IsTemporary && box.ItemCount == 3 && !box.Definition.Items[1].CanOpen
            && saved.Bounds == exported.Bounds && saved.MonitorId == exported.MonitorId && saved.IconIdentities.SequenceEqual(exported.IconIdentities)
            && File.ReadAllBytes(exportPath).SequenceEqual(exportBytes), "导入成功后一次性替换并保存，缺失入口与原屏数据都保留，导入文件不变");
        SaveImage(this, Path.Combine(output, "layout-import.png"));
        Undo_Click(this, new RoutedEventArgs());
        Check(service.Windows.Count == initial.Length && RequireZone().Title == "已应用但尚未保存的标题"
            && _store.Load(_configPath).GetZone("work").Title == RequireZone().Title
            && _store.Load(BeforeImportPath).GetZone("work").Title == RequireZone().Title, "撤销导入写回原布局，独立备份也保留导入前未保存的编辑");

        bool BackupIsUnchanged() => beforeImportBytes is null ? !File.Exists(BeforeImportPath) : File.ReadAllBytes(BeforeImportPath).SequenceEqual(beforeImportBytes);

        void Check(bool success, string label)
        {
            if (!success) throw new InvalidOperationException(label + "；状态：" + StatusText.Text);
            report.Add("PASS: " + label);
        }
    }
}
