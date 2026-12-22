using DesktopZones.Core.Desktop;
using DesktopZones.Core.Geometry;
using DesktopZones.Core.Zones;
using DesktopZones.Infrastructure.Snapshots;

namespace DesktopZones.Infrastructure.Tests.Snapshots;

public sealed class DesktopLayoutRecoveryStoreTests
{
    [Fact]
    public void Recovery_PersistsOnlyAffectedIcons_AndRejectsChangedMonitorEnvironment()
    {
        var root = Path.Combine(Path.GetTempPath(), "DesktopZones.RecoveryTests", Guid.NewGuid().ToString("N"));
        var path = Path.Combine(root, "last.json");
        var icons = new[]
        {
            new DesktopIcon(0, "A", null, null, null, DesktopIconKind.Folder, new PixelPoint(14, 137)),
            new DesktopIcon(1, "B", null, null, null, DesktopIconKind.Shortcut, new PixelPoint(90, 137)),
        };
        var snapshot = new DesktopSnapshot(123, 2, 1, new PixelSize(76, 100), null, false, 4, icons, []);
        var coordinates = new DesktopIconCoordinateSpace(new PixelPoint(0, -135));
        var monitors = new[] { new DesktopZoneMonitor("screen", new PixelRect(0, -135, 1920, 1080), new PixelRect(0, -135, 1920, 1032)) };
        try
        {
            var store = new DesktopLayoutRecoveryStore();
            store.Save(path, snapshot, [new DesktopIconMove(0, "display:A", icons[0].Position, new PixelPoint(200, 300))], coordinates, monitors);
            var loaded = store.Load(path);
            Assert.Equal(icons[0], Assert.Single(loaded.Snapshot.Icons));
            Assert.Equal(2, loaded.Snapshot.ItemCount);
            loaded.EnsureSameDisplayEnvironment(coordinates, monitors);
            Assert.Throws<InvalidOperationException>(() => loaded.EnsureSameDisplayEnvironment(default, monitors));
            Assert.Throws<InvalidOperationException>(() => loaded.EnsureSameDisplayEnvironment(coordinates, []));
            Assert.Empty(Directory.GetFiles(root, "*.tmp"));
            var current = snapshot with { Icons = [icons[0] with { Position = new PixelPoint(200, 300) }, icons[1]] };
            var restore = DesktopIconMovePlanner.CreateRestorePlan(current, loaded.Snapshot);
            Assert.Equal(icons[0].Position, Assert.Single(restore.Moves).TargetPosition);
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, true);
            }
        }
    }
}
