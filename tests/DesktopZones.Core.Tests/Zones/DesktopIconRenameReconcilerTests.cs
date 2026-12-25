using DesktopZones.Core.Desktop;
using DesktopZones.Core.Geometry;
using DesktopZones.Core.Zones;

namespace DesktopZones.Core.Tests.Zones;

public sealed class DesktopIconRenameReconcilerTests
{
    private static readonly DesktopIcon Old = Icon("资料");
    private static readonly DesktopIcon Renamed = Icon("新资料");
    private static readonly DesktopIcon Other = Icon("其他");

    [Fact]
    public void Match_FollowsConfirmedRenameChainWithoutChangingOrderOrMembership()
    {
        var temporary = Icon("中间名");
        var confirmed = DesktopIconRenameReconciler.Match([Old, Other], [Renamed, Other],
            [Rename(Old, temporary), Rename(temporary, Renamed)]);
        var before = Zone("work", Other, Old);

        var updated = Assert.Single(DesktopIconRenameReconciler.RemapAssignments([before], confirmed));

        Assert.Equal([Identity(Other), Identity(Renamed)], updated.IconIdentities);
        Assert.Equal(before.Bounds, updated.Bounds);
        Assert.True(updated.IsLocked);
    }

    [Fact]
    public void Match_DoesNotInferRenameFromSimilarNamesOrDiscardDeletedAssignment()
    {
        var confirmed = DesktopIconRenameReconciler.Match([Old], [Renamed], []);
        var before = Zone("work", Old);

        Assert.Empty(confirmed);
        Assert.Same(before, Assert.Single(DesktopIconRenameReconciler.RemapAssignments([before], confirmed)));
        Assert.False(Assert.Single(DesktopBoxContentResolver.Resolve(before, [Renamed])).CanOpen);
    }

    [Fact]
    public void Match_RequiresUniqueDestinationAndOldPathToBeAbsent()
    {
        var change = Rename(Old, Renamed);
        Assert.Empty(DesktopIconRenameReconciler.Match([Old, Old], [Renamed], [change]));
        Assert.Empty(DesktopIconRenameReconciler.Match([Old], [Renamed, Renamed], [change]));
        Assert.Empty(DesktopIconRenameReconciler.Match([Old], [Old, Renamed], [change]));
        Assert.Empty(DesktopIconRenameReconciler.Match([Old, Renamed], [Renamed], [change]));
    }

    [Fact]
    public void RemapAssignments_DoesNotOverwriteAnExistingDestinationAssignment()
    {
        var source = Zone("work", Old);
        var destination = Zone("daily", Renamed);
        var confirmed = DesktopIconRenameReconciler.Match([Old], [Renamed], [Rename(Old, Renamed)]);

        Assert.Equal([source, destination], DesktopIconRenameReconciler.RemapAssignments([source, destination], confirmed));
    }

    private static DesktopIcon Icon(string name) => new(0, name, null, @"C:\Temp\Desktop\" + name, null, DesktopIconKind.Folder, default);
    private static string Identity(DesktopIcon icon) => DesktopIconIdentityResolver.Resolve(icon);
    private static DesktopPathRename Rename(DesktopIcon old, DesktopIcon next) => new(old.FileSystemPath!, next.FileSystemPath!);
    private static DesktopZone Zone(string id, params DesktopIcon[] icons) => new(id, id, "display", new NormalizedRect(0, 0, 0.2, 0.2),
        isLocked: true, iconIdentities: icons.Select(Identity));
}
