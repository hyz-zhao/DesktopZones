using DesktopZones.Core.Geometry;
using DesktopZones.Core.Zones;
using DesktopZones.Infrastructure.Configuration;

namespace DesktopZones.Infrastructure.Tests.Configuration;

public sealed class ZoneLayoutTransferTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "DesktopZones.TransferTests", Guid.NewGuid().ToString("N"));
    private string ConfigDirectory => Path.Combine(_root, "data");
    private string ExportPath => Path.Combine(_root, "我的布局.json");

    public ZoneLayoutTransferTests() => Directory.CreateDirectory(_root);

    [Fact]
    public void Export_RoundTripsLayoutAndUnresolvedIconsWithoutTouchingTheActiveConfiguration()
    {
        var store = new ZoneConfigurationStore();
        var configPath = Path.Combine(ConfigDirectory, "zones.json");
        var saved = Layout("已保存");
        var workspace = Layout("已应用但未保存");
        store.Save(configPath, saved);
        var previousConfig = File.ReadAllBytes(configPath);
        File.WriteAllText(ExportPath, "previous export");
        File.WriteAllText(ExportPath + ".bak", "unrelated file");

        ZoneLayoutTransfer.Export(ExportPath, ConfigDirectory, workspace);
        var restored = Assert.Single(ZoneLayoutTransfer.ReadImport(ExportPath).Zones);
        var expected = Assert.Single(workspace.Zones);

        Assert.Equal(expected.Title, restored.Title);
        Assert.Equal(expected.MonitorId, restored.MonitorId);
        Assert.Equal(expected.Bounds, restored.Bounds);
        Assert.Equal(expected.Style, restored.Style);
        Assert.Equal(expected.Layout, restored.Layout);
        Assert.Equal(expected.IconIdentities, restored.IconIdentities);
        Assert.True(restored.IsLocked);
        Assert.Equal(previousConfig, File.ReadAllBytes(configPath));
        Assert.Equal("unrelated file", File.ReadAllText(ExportPath + ".bak"));
    }

    [Fact]
    public void Export_RefusesToOverwriteFilesInTheApplicationDataDirectory()
    {
        var configPath = Path.Combine(ConfigDirectory, "zones.json");
        new ZoneConfigurationStore().Save(configPath, Layout("原布局"));
        var bytes = File.ReadAllBytes(configPath);

        Assert.Throws<InvalidOperationException>(() => ZoneLayoutTransfer.Export(configPath, ConfigDirectory, Layout("不应写入")));
        Assert.Throws<InvalidOperationException>(() => ZoneLayoutTransfer.Export(Path.Combine(ConfigDirectory, "layout-history", "old.json"), ConfigDirectory, Layout("不应写入")));
        Assert.Equal(bytes, File.ReadAllBytes(configPath));
        Assert.False(Directory.Exists(Path.Combine(ConfigDirectory, "layout-history")));
    }

    [Theory]
    [InlineData("{not-json}")]
    [InlineData("{\"schemaVersion\":999,\"zones\":[]}")]
    [InlineData("{\"schemaVersion\":1,\"zones\":[{}]}")]
    public void ReadImport_RejectsInvalidInputWithoutChangingIt(string json)
    {
        File.WriteAllText(ExportPath, json);

        Assert.Throws<InvalidDataException>(() => ZoneLayoutTransfer.ReadImport(ExportPath));
        Assert.Equal(json, File.ReadAllText(ExportPath));
    }

    [Fact]
    public void ReadImport_RejectsExcessiveGeometryBeforeItCanBeUsedToOpenWindows()
    {
        var zone = Layout("越界").Zones[0].SetLocked(false).MoveTo(new NormalizedRect(1e210, 0, 0.2, 0.2));
        new ZoneConfigurationStore().Save(ExportPath, new DesktopZoneWorkspace([zone]));

        Assert.Throws<InvalidDataException>(() => ZoneLayoutTransfer.ReadImport(ExportPath));
    }

    [Fact]
    public void ReadImport_AcceptsLegacyConfigurationsAndKeepsSavedBounds()
    {
        var store = new ZoneConfigurationStore();
        var original = Layout("旧布局");
        store.Save(ExportPath, original);
        File.WriteAllText(ExportPath, File.ReadAllText(ExportPath).Replace("\"boxLayoutVersion\": 1", "\"boxLayoutVersion\": 0"));

        var imported = Assert.Single(ZoneLayoutTransfer.ReadImport(ExportPath).Zones);

        Assert.Equal(original.Zones[0].Bounds, imported.Bounds);
    }

    [Fact]
    public void ReadImport_RejectsOversizedFilesBeforeParsing()
    {
        using (var stream = File.Create(ExportPath)) stream.SetLength(4 * 1024 * 1024 + 1);

        var exception = Assert.Throws<InvalidDataException>(() => ZoneLayoutTransfer.ReadImport(ExportPath));
        Assert.Contains("4 MB", exception.Message);
    }

    [Fact]
    public void ReadImport_RejectsLayoutsThatWouldCreateTooManyWindows()
    {
        var zones = Enumerable.Range(0, 65).Select(index => new DesktopZone(index.ToString(), "收纳框", "screen",
            new NormalizedRect(0, 0, 0.4, 0.4)));
        new ZoneConfigurationStore().Save(ExportPath, new DesktopZoneWorkspace(zones));

        Assert.Throws<InvalidDataException>(() => ZoneLayoutTransfer.ReadImport(ExportPath));
    }

    private static DesktopZoneWorkspace Layout(string title) => new([
        new DesktopZone("work", title, "曾连接的显示器", new NormalizedRect(-0.02, 0.1, 0.55, 0.6),
            new DesktopZoneStyle("glass-dark", 0xFF123456), new DesktopZoneLayoutOptions(sortMode: DesktopZoneSortMode.Kind),
            ["path:B", "path:A"], isLocked: true),
    ]);

    public void Dispose() => Directory.Delete(_root, recursive: true);
}
