using DesktopZones.Core.Geometry;
using DesktopZones.Core.Zones;
using DesktopZones.Infrastructure.Configuration;

namespace DesktopZones.Infrastructure.Tests.Configuration;

public sealed class ZoneConfigurationStoreTests
{
    [Fact]
    public void LegacyLayout_MarkedForCompactUpgrade_OnlyUntilNextSave()
    {
        WithPath(path =>
        {
            File.WriteAllText(path, "{\"schemaVersion\":1,\"zones\":[]}");
            var store = new ZoneConfigurationStore();
            var workspace = store.Load(path, out var legacy);
            Assert.True(legacy);
            store.Save(path, workspace);
            store.Load(path, out var stillLegacy);
            Assert.False(stillLegacy);
            Assert.Contains("boxLayoutVersion", File.ReadAllText(path));
        });
    }

    [Fact]
    public void SaveLoad_RoundTripsAllZonePropertiesAndOrder_WithUtf8AndBackup()
    {
        WithPath(path =>
        {
            var store = new ZoneConfigurationStore();
            var original = new DesktopZone("work", "工作", "negative-display",
                new NormalizedRect(0.12, 0.15, 0.4, 0.5),
                new DesktopZoneStyle("blue", 0xFF123456, 0.25, 0.6, 10, 2, 30),
                new DesktopZoneLayoutOptions(DesktopZoneLayoutDirection.Column, DesktopZoneSortMode.Kind, 14),
                ["path:B", "path:A"], true, true);
            store.Save(path, new DesktopZoneWorkspace([original]));
            var restored = Assert.Single(store.Load(path).Zones);
            Assert.Equal(original.Id, restored.Id);
            Assert.Equal(original.Title, restored.Title);
            Assert.Equal(original.MonitorId, restored.MonitorId);
            Assert.Equal(original.Bounds, restored.Bounds);
            Assert.Equal(original.Style, restored.Style);
            Assert.Equal(original.Layout, restored.Layout);
            Assert.Equal(original.IconIdentities, restored.IconIdentities);
            Assert.True(restored.IsLocked);
            Assert.True(restored.IsCollapsed);
            Assert.Contains("工作", File.ReadAllText(path));
            var bytes = File.ReadAllBytes(path);
            Assert.False(bytes.Take(3).SequenceEqual(new byte[] { 0xEF, 0xBB, 0xBF }));

            store.Save(path, new DesktopZoneWorkspace([original.Rename("新标题")]));
            Assert.Equal("新标题", Assert.Single(store.Load(path).Zones).Title);
            Assert.Equal("工作", Assert.Single(store.Load(path + ".bak").Zones).Title);
            Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(path)!, "*.tmp"));
        });
    }

    [Theory]
    [InlineData("{invalid}")]
    [InlineData("{\"schemaVersion\":999,\"zones\":[]}")]
    [InlineData("{\"schemaVersion\":1,\"zones\":null}")]
    [InlineData("{\"schemaVersion\":1,\"zones\":[null]}")]
    [InlineData("{\"schemaVersion\":1,\"zones\":[{}]}")]
    public void Load_RejectsCorruptOrUnknownConfiguration_WithoutModifyingIt(string json)
    {
        WithPath(path =>
        {
            File.WriteAllText(path, json);
            Assert.Throws<InvalidDataException>(() => new ZoneConfigurationStore().Load(path));
            Assert.Equal(json, File.ReadAllText(path));
        });
    }

    [Fact]
    public void Load_RejectsDuplicateOwnership()
    {
        WithPath(path =>
        {
            var store = new ZoneConfigurationStore();
            var workspace = new DesktopZoneWorkspace(
            [
                new DesktopZone("a", "甲", "screen", new NormalizedRect(0, 0, 0.4, 0.4), iconIdentities: ["path:A"]),
                new DesktopZone("b", "乙", "screen", new NormalizedRect(0.5, 0, 0.4, 0.4), iconIdentities: ["path:B"]),
            ]);
            store.Save(path, workspace);
            var json = File.ReadAllText(path).Replace("path:B", "path:A");
            File.WriteAllText(path, json);
            Assert.Throws<InvalidDataException>(() => store.Load(path));
        });
    }

    private static void WithPath(Action<string> test)
    {
        var directory = Path.Combine(Path.GetTempPath(), "DesktopZones.ConfigTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            test(Path.Combine(directory, "zones.json"));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }
}
