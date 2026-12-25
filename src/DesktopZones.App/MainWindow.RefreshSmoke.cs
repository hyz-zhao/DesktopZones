using System.IO;
using DesktopZones.Core.Desktop;
using DesktopZones.Core.Zones;

namespace DesktopZones.App;

public partial class MainWindow
{
    private async Task RunRefreshSmokeAsync(string output, List<string> report)
    {
        // 使用真实的文件监视事件，但只访问程序目录内的模拟桌面。
        var root = Path.Combine(output, "refresh-fixtures", Guid.NewGuid().ToString("N"));
        var personal = Directory.CreateDirectory(Path.Combine(root, "个人桌面")).FullName;
        var shared = Directory.CreateDirectory(Path.Combine(root, "公共桌面")).FullName;
        var oldPath = Path.Combine(personal, "项目资料.txt");
        var newPath = Path.Combine(personal, "改名后的资料.txt");
        const string marker = "isolated fixture";
        File.WriteAllText(oldPath, marker);

        var reads = 0;
        var incomplete = false;
        var fail = false;
        var template = _snapshot;
        _snapshot = FixtureSnapshot();
        _workspace = new DesktopZoneWorkspace();
        CreateInitialZones();
        var oldId = DesktopIconIdentityResolver.Resolve(_snapshot.Icons.Single());
        _workspace.AssignIcon("work", oldId);
        RefreshAll("work");
        SaveConfiguration();
        ToggleBoxes();
        var box = _boxes!.Windows.Single(window => window.Definition.Zone.Id == "work");
        StartDesktopWatch([personal, shared], () =>
        {
            reads++;
            if (fail) throw new IOException("测试模拟 Explorer 暂不可用");
            var result = FixtureSnapshot();
            return Task.FromResult(incomplete ? result with { ItemCount = result.ItemCount + 1 } : result);
        });

        ZoneTitle.Text = "尚未应用的区域名称";
        IsEnabled = false;
        File.WriteAllText(Path.Combine(shared, "公共项目.txt"), marker);
        File.WriteAllText(Path.Combine(shared, "文件二.txt"), marker);
        await Task.Delay(850);
        Check(reads == 0, "用户忙碌时推迟自动刷新");
        IsEnabled = true;
        await WaitForAsync(() => _snapshot.Icons.Count == 3);
        Check(reads == 1 && _workspace.GetZone("work").IconIdentities.SequenceEqual([oldId]), "批量事件合并为一次扫描，新增桌面图标保持未分组");
        Check(ZoneTitle.Text == "尚未应用的区域名称" && SelectedZone?.Id == "work", "后台刷新不覆盖正在编辑的区域名称或切换区域");

        var originalZone = _workspace.GetZone("work");
        File.Move(oldPath, newPath);
        await WaitForAsync(() => box.Definition.Items.Single().Icon?.FileSystemPath == newPath);
        var renamedId = box.Definition.Items.Single().Identity;
        Check(renamedId != oldId && _store.Load(_configPath).FindZoneIdForIcon(renamedId) == "work"
            && _workspace.GetZone("work").Bounds == originalZone.Bounds && File.ReadAllText(newPath) == marker,
            "真实文件重命名事件会更新框内名称并保存原归属，不改文件内容或框位置");

        var previous = _snapshot;
        incomplete = true;
        File.Delete(newPath);
        await WaitForAsync(() => StatusText.Text.Contains("自动刷新失败", StringComparison.Ordinal));
        Check(ReferenceEquals(_snapshot, previous) && box.Definition.Items.Single().CanOpen
            && _store.Load(_configPath).FindZoneIdForIcon(renamedId) == "work", "不完整的扫描不能替换视图或清除已保存归属");

        incomplete = false;
        fail = true;
        File.WriteAllText(Path.Combine(shared, "触发失败.txt"), marker);
        await WaitForAsync(() => StatusText.Text.Contains("测试模拟 Explorer 暂不可用", StringComparison.Ordinal));
        Check(ReferenceEquals(_snapshot, previous) && box.Definition.Items.Single().CanOpen, "读取异常时保留上次扫描结果");

        fail = false;
        File.WriteAllText(Path.Combine(shared, "触发恢复.txt"), marker);
        await WaitForAsync(() => !box.Definition.Items.Single().CanOpen);
        Check(_store.Load(_configPath).FindZoneIdForIcon(renamedId) == "work", "确认删除后显示失效占位，但保留归属和顺序");

        File.WriteAllText(newPath, marker);
        await WaitForAsync(() => box.Definition.Items.Single().CanOpen);
        Check(box.Definition.Items.Single().Identity == renamedId && _workspace.FindZoneIdForIcon(renamedId) == "work", "原路径重新出现后，入口自动恢复可用");

        DesktopSnapshot FixtureSnapshot()
        {
            var icons = Directory.EnumerateFiles(personal).Concat(Directory.EnumerateFiles(shared)).Order(StringComparer.Ordinal)
                .Select((path, index) => new DesktopIcon(index, Path.GetFileNameWithoutExtension(path), path, path, null, DesktopIconKind.File, default)).ToArray();
            return template with { DesktopWindowHandle = 1, ItemCount = icons.Length, Icons = icons };
        }

        void Check(bool condition, string label)
        {
            if (!condition) throw new InvalidOperationException(label + "；当前状态：" + StatusText.Text);
            report.Add("PASS: " + label);
        }

        async Task WaitForAsync(Func<bool> condition)
        {
            for (var attempt = 0; attempt < 70 && !condition(); attempt++) await Task.Delay(100);
            if (!condition()) throw new InvalidOperationException("等待自动刷新超时。状态：" + StatusText.Text);
        }
    }
}
