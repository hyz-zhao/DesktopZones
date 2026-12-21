using DesktopZones.Core.Desktop;
using DesktopZones.Core.Geometry;
using DesktopZones.Infrastructure.Snapshots;

namespace DesktopZones.Infrastructure.Tests.Snapshots;

public sealed class DesktopSnapshotStoreTests : IDisposable
{
    private readonly string _testRoot =
        Path.GetFullPath(Path.Combine(Path.GetTempPath(), "DesktopZones.Tests"));
    private readonly string _tempDirectory;

    public DesktopSnapshotStoreTests()
    {
        _tempDirectory = Path.Combine(_testRoot, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDirectory);
    }

    [Fact]
    public void SaveAndLoad_RoundTripsFullSnapshotAndDocumentMetadata()
    {
        var store = new DesktopSnapshotStore();
        var path = Path.Combine(_tempDirectory, "snapshots", "desktop.json");
        var savedAt = new DateTimeOffset(2026, 12, 21, 10, 30, 0, TimeSpan.FromHours(8));
        var snapshot = CreateSnapshot();

        var savedDocument = store.Save(path, snapshot, savedAt);
        var loadedDocument = store.Load(path);

        Assert.Equal(DesktopSnapshotStore.CurrentSchemaVersion, savedDocument.SchemaVersion);
        Assert.Equal(savedAt, savedDocument.SavedAtUtc);
        Assert.Equal(savedDocument.SchemaVersion, loadedDocument.SchemaVersion);
        Assert.Equal(savedAt, loadedDocument.SavedAtUtc);
        Assert.Equal(savedDocument.Snapshot.DesktopWindowHandle, loadedDocument.Snapshot.DesktopWindowHandle);
        Assert.Equal(savedDocument.Snapshot.ItemCount, loadedDocument.Snapshot.ItemCount);
        Assert.Equal(savedDocument.Snapshot.ViewMode, loadedDocument.Snapshot.ViewMode);
        Assert.Equal(savedDocument.Snapshot.Spacing, loadedDocument.Snapshot.Spacing);
        Assert.Equal(savedDocument.Snapshot.DefaultSpacing, loadedDocument.Snapshot.DefaultSpacing);
        Assert.Equal(savedDocument.Snapshot.AutoArrange, loadedDocument.Snapshot.AutoArrange);
        Assert.Equal(savedDocument.Snapshot.FolderFlags, loadedDocument.Snapshot.FolderFlags);
        Assert.Equal(savedDocument.Snapshot.Icons.Count, loadedDocument.Snapshot.Icons.Count);
        Assert.Equal(savedDocument.Snapshot.Icons[0], loadedDocument.Snapshot.Icons[0]);
        Assert.Equal(savedDocument.Snapshot.Icons[1], loadedDocument.Snapshot.Icons[1]);
        Assert.Equal(savedDocument.Snapshot.Warnings, loadedDocument.Snapshot.Warnings);
        Assert.Equal(0x1234, loadedDocument.Snapshot.DesktopWindowHandle);
        Assert.Equal(2, loadedDocument.Snapshot.ItemCount);
        Assert.False(loadedDocument.Snapshot.AutoArrange);
        Assert.Equal(0x40200224u, loadedDocument.Snapshot.FolderFlags);
        Assert.Equal(new PixelPoint(-120, -80), loadedDocument.Snapshot.Icons[0].Position);
        Assert.Equal(DesktopIconKind.Shortcut, loadedDocument.Snapshot.Icons[0].Kind);
        Assert.False(loadedDocument.Snapshot.Icons[1].PositionAvailable);
        Assert.Equal("示例警告", loadedDocument.Snapshot.Warnings[0]);

        var rawJson = File.ReadAllText(path);
        Assert.Contains("\"schemaVersion\": 1", rawJson);
        Assert.Contains("\"kind\": \"Shortcut\"", rawJson);
    }

    [Fact]
    public void Save_ReplacesExistingFile_AndLeavesNoTemporaryFiles()
    {
        var store = new DesktopSnapshotStore();
        var path = Path.Combine(_tempDirectory, "desktop.json");
        var first = CreateSnapshot() with { ItemCount = 2 };
        var second = first with { ItemCount = 7 };

        store.Save(path, first);
        store.Save(path, second);

        var loaded = store.Load(path);
        Assert.Equal(7, loaded.Snapshot.ItemCount);

        var files = Directory.GetFiles(_tempDirectory);
        var file = Assert.Single(files);
        Assert.Equal(Path.GetFileName(path), Path.GetFileName(file));
        Assert.DoesNotContain(files, item => item.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Load_RejectsUnsupportedSchemaVersion()
    {
        var path = Path.Combine(_tempDirectory, "unsupported.json");
        File.WriteAllText(
            path,
            """
            {
              "schemaVersion": 999,
              "savedAtUtc": "2026-12-21T00:00:00+00:00",
              "snapshot": {
                "desktopWindowHandle": 0,
                "itemCount": 0,
                "viewMode": null,
                "spacing": null,
                "defaultSpacing": null,
                "autoArrange": false,
                "folderFlags": null,
                "icons": [],
                "warnings": []
              }
            }
            """);

        var exception = Assert.Throws<InvalidDataException>(
            () => new DesktopSnapshotStore().Load(path));

        Assert.Contains("不支持快照版本 999", exception.Message);
    }

    [Fact]
    public void Load_RejectsInvalidJson()
    {
        var path = Path.Combine(_tempDirectory, "invalid.json");
        File.WriteAllText(path, "{ not valid json");

        var exception = Assert.Throws<InvalidDataException>(
            () => new DesktopSnapshotStore().Load(path));

        Assert.Contains("不是有效的 DesktopZones JSON", exception.Message);
    }

    public void Dispose()
    {
        var resolvedRoot = Path.GetFullPath(_testRoot) + Path.DirectorySeparatorChar;
        var resolvedDirectory = Path.GetFullPath(_tempDirectory);

        if (resolvedDirectory.StartsWith(resolvedRoot, StringComparison.OrdinalIgnoreCase)
            && Directory.Exists(resolvedDirectory))
        {
            Directory.Delete(resolvedDirectory, recursive: true);
        }
    }

    private static DesktopSnapshot CreateSnapshot()
    {
        return new DesktopSnapshot(
            DesktopWindowHandle: 0x1234,
            ItemCount: 2,
            ViewMode: 1,
            Spacing: new PixelSize(96, 100),
            DefaultSpacing: new PixelSize(96, 49),
            AutoArrange: false,
            FolderFlags: 0x40200224,
            Icons:
            [
                new DesktopIcon(
                    0,
                    "工作.lnk",
                    @"C:\Users\Demo\Desktop\工作.lnk",
                    @"C:\Users\Demo\Desktop\工作.lnk",
                    "AQAAAA==",
                    DesktopIconKind.Shortcut,
                    new PixelPoint(-120, -80)),
                new DesktopIcon(
                    1,
                    "此电脑",
                    "::{20D04FE0-3AEA-1069-A2D8-08002B30309D}",
                    null,
                    "BAAB",
                    DesktopIconKind.System,
                    new PixelPoint(10, 20),
                    PositionAvailable: false),
            ],
            Warnings: ["示例警告"]);
    }
}