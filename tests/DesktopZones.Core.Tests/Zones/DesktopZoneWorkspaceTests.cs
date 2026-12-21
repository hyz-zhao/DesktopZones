using DesktopZones.Core.Desktop;
using DesktopZones.Core.Geometry;
using DesktopZones.Core.Zones;

namespace DesktopZones.Core.Tests.Zones;

public sealed class DesktopZoneWorkspaceTests
{
    [Fact]
    public void Lifecycle_CreatesRenamesMovesResizesLocksAndDeletesZone()
    {
        var workspace = new DesktopZoneWorkspace();

        var created = workspace.CreateZone(
            " zone-work ",
            "工作",
            "DISPLAY1",
            new NormalizedRect(0.1, 0.1, 0.4, 0.5));

        Assert.Equal("zone-work", created.Id);
        Assert.Single(workspace.Zones);

        var renamed = workspace.RenameZone("zone-work", " 日常工作 ");
        Assert.Equal("日常工作", renamed.Title);

        var moved = workspace.MoveZone("zone-work", new NormalizedRect(0.2, 0.15, 0.4, 0.5));
        Assert.Equal(new NormalizedRect(0.2, 0.15, 0.4, 0.5), moved.Bounds);

        var resized = workspace.ResizeZone("zone-work", 0.5, 0.6);
        Assert.Equal(new NormalizedRect(0.2, 0.15, 0.5, 0.6), resized.Bounds);

        var locked = workspace.SetZoneLocked("zone-work", true);
        Assert.True(locked.IsLocked);

        workspace.SetZoneLocked("zone-work", false);
        workspace.DeleteZone("zone-work");

        Assert.Empty(workspace.Zones);
        var exception = Assert.Throws<DesktopZoneException>(() => workspace.GetZone("zone-work"));
        Assert.Equal(DesktopZoneErrorCode.ZoneNotFound, exception.Code);
    }

    [Fact]
    public void LockedZone_RejectsMoveResizeAndDelete()
    {
        var workspace = new DesktopZoneWorkspace();
        workspace.CreateZone(
            "zone-work",
            "工作",
            "DISPLAY1",
            new NormalizedRect(0.1, 0.1, 0.4, 0.5),
            isLocked: true);

        var moveException = Assert.Throws<DesktopZoneException>(
            () => workspace.MoveZone("zone-work", new NormalizedRect(0.2, 0.2, 0.4, 0.5)));
        var resizeException = Assert.Throws<DesktopZoneException>(
            () => workspace.ResizeZone("zone-work", 0.5, 0.5));
        var deleteException = Assert.Throws<DesktopZoneException>(
            () => workspace.DeleteZone("zone-work"));

        Assert.Equal(DesktopZoneErrorCode.ZoneLocked, moveException.Code);
        Assert.Equal(DesktopZoneErrorCode.ZoneLocked, resizeException.Code);
        Assert.Equal(DesktopZoneErrorCode.ZoneLocked, deleteException.Code);
        Assert.Single(workspace.Zones);
    }

    [Fact]
    public void AssignIcon_MovesOwnershipToNewZone_AndKeepsOrder()
    {
        var workspace = CreateWorkspaceWithTwoZones();

        workspace.AssignIcon("zone-work", "path:A");
        workspace.AssignIcon("zone-work", "path:B");
        workspace.AssignIcon("zone-personal", "path:C");
        workspace.AssignIcon("zone-personal", "path:A", order: 0);

        Assert.Equal(["path:B"], workspace.GetZone("zone-work").IconIdentities);
        Assert.Equal(["path:A", "path:C"], workspace.GetZone("zone-personal").IconIdentities);
        Assert.Equal("zone-personal", workspace.FindZoneIdForIcon("path:A"));
        Assert.Equal("zone-work", workspace.FindZoneIdForIcon("path:B"));
    }

    [Fact]
    public void AssignIcon_WithOrder_InsertsAndReordersWithinZone()
    {
        var workspace = CreateWorkspaceWithTwoZones();
        workspace.AssignIcon("zone-work", "path:A");
        workspace.AssignIcon("zone-work", "path:B");
        workspace.AssignIcon("zone-work", "path:C");

        workspace.AssignIcon("zone-work", "path:C", order: 0);
        workspace.AssignIcon("zone-work", "path:X", order: 2);

        Assert.Equal(
            ["path:C", "path:A", "path:X", "path:B"],
            workspace.GetZone("zone-work").IconIdentities);
    }

    [Fact]
    public void ReorderZoneIcons_RequiresExactCurrentSet()
    {
        var workspace = CreateWorkspaceWithTwoZones();
        workspace.AssignIcon("zone-work", "path:A");
        workspace.AssignIcon("zone-work", "path:B");

        var reordered = workspace.ReorderZoneIcons("zone-work", ["path:B", "path:A"]);
        Assert.Equal(["path:B", "path:A"], reordered.IconIdentities);

        var missingException = Assert.Throws<DesktopZoneException>(
            () => workspace.ReorderZoneIcons("zone-work", ["path:B"]));
        var extraException = Assert.Throws<DesktopZoneException>(
            () => workspace.ReorderZoneIcons("zone-work", ["path:B", "path:A", "path:C"]));
        var duplicateException = Assert.Throws<DesktopZoneException>(
            () => workspace.ReorderZoneIcons("zone-work", ["path:B", "path:B"]));

        Assert.Equal(DesktopZoneErrorCode.InvalidIconOrder, missingException.Code);
        Assert.Equal(DesktopZoneErrorCode.InvalidIconOrder, extraException.Code);
        Assert.Equal(DesktopZoneErrorCode.InvalidIconOrder, duplicateException.Code);
    }

    [Fact]
    public void UnassignIcon_RemovesOwnership_AndReturnsItToUngrouped()
    {
        var workspace = CreateWorkspaceWithTwoZones();
        var icon = CreateIcon(0, "A", @"C:\Desktop\A.lnk");
        var identity = DesktopIconIdentityResolver.Resolve(icon);
        workspace.AssignIcon("zone-work", identity);
        workspace.Reconcile([icon]);

        Assert.True(workspace.UnassignIcon(identity));
        Assert.False(workspace.UnassignIcon(identity));
        Assert.Empty(workspace.GetZone("zone-work").IconIdentities);
        Assert.Equal([identity], workspace.UngroupedIconIdentities);
    }

    [Fact]
    public void Reconcile_PreservesExisting_RemovesMissing_AndReportsNewUngroupedIcons()
    {
        var workspace = CreateWorkspaceWithTwoZones();
        var iconA = CreateIcon(0, "A", @"C:\Desktop\A.lnk");
        var iconB = CreateIcon(1, "B", @"C:\Desktop\B.lnk");
        var iconC = CreateIcon(2, "C", @"C:\Desktop\C.lnk");
        var identityA = DesktopIconIdentityResolver.Resolve(iconA);
        var identityB = DesktopIconIdentityResolver.Resolve(iconB);
        var identityC = DesktopIconIdentityResolver.Resolve(iconC);
        const string missingIdentity = @"path:C:\DESKTOP\MISSING.LNK";

        workspace.AssignIcon("zone-work", identityA);
        workspace.AssignIcon("zone-work", missingIdentity);

        var result = workspace.Reconcile([iconA, iconB, iconC]);

        Assert.Equal([identityA, identityB, identityC], result.PresentIconIdentities);
        Assert.Equal([identityA], result.AssignedIconIdentities);
        Assert.Equal([identityB, identityC], result.UngroupedIconIdentities);
        Assert.Equal([missingIdentity], result.RemovedMissingIconIdentities);
        Assert.Empty(result.AmbiguousIconIdentities);
        Assert.Equal([identityA], workspace.GetZone("zone-work").IconIdentities);
        Assert.Equal([identityB, identityC], workspace.UngroupedIconIdentities);

        workspace.AssignIcon("zone-personal", identityB);
        Assert.Equal([identityC], workspace.UngroupedIconIdentities);
    }

    [Fact]
    public void Reconcile_ReportsAmbiguousIdentities_WithoutDroppingExistingAssignment()
    {
        var workspace = CreateWorkspaceWithTwoZones();
        var first = CreateIcon(0, "重复");
        var second = CreateIcon(1, "重复");
        const string identity = "display:重复";
        workspace.AssignIcon("zone-work", identity);

        var result = workspace.Reconcile([first, second]);

        Assert.Equal([identity], result.PresentIconIdentities);
        Assert.Equal([identity], result.AssignedIconIdentities);
        Assert.Empty(result.UngroupedIconIdentities);
        Assert.Equal([identity], result.AmbiguousIconIdentities);
        Assert.Equal([identity], workspace.GetZone("zone-work").IconIdentities);
        Assert.Empty(workspace.UngroupedIconIdentities);
    }

    [Fact]
    public void Constructor_RejectsDuplicateZoneIds()
    {
        var bounds = new NormalizedRect(0.1, 0.1, 0.4, 0.4);
        var first = new DesktopZone("zone-1", "一", "DISPLAY1", bounds);
        var second = new DesktopZone("zone-1", "二", "DISPLAY1", bounds);

        var exception = Assert.Throws<DesktopZoneException>(
            () => new DesktopZoneWorkspace([first, second]));

        Assert.Equal(DesktopZoneErrorCode.DuplicateZoneId, exception.Code);
    }

    [Fact]
    public void Constructor_RejectsCrossZoneIconOwnership()
    {
        var bounds = new NormalizedRect(0.1, 0.1, 0.4, 0.4);
        var first = new DesktopZone(
            "zone-1",
            "一",
            "DISPLAY1",
            bounds,
            iconIdentities: ["path:A"]);
        var second = new DesktopZone(
            "zone-2",
            "二",
            "DISPLAY1",
            bounds,
            iconIdentities: ["path:A"]);

        var exception = Assert.Throws<DesktopZoneException>(
            () => new DesktopZoneWorkspace([first, second]));

        Assert.Equal(DesktopZoneErrorCode.DuplicateIconAssignment, exception.Code);
    }

    private static DesktopZoneWorkspace CreateWorkspaceWithTwoZones()
    {
        var bounds = new NormalizedRect(0.1, 0.1, 0.4, 0.4);
        return new DesktopZoneWorkspace(
        [
            new DesktopZone("zone-work", "工作", "DISPLAY1", bounds),
            new DesktopZone("zone-personal", "个人", "DISPLAY1", bounds),
        ]);
    }

    private static DesktopIcon CreateIcon(
        int index,
        string displayName,
        string? fileSystemPath = null)
    {
        return new DesktopIcon(
            index,
            displayName,
            ParsingName: null,
            FileSystemPath: fileSystemPath,
            ItemId: null,
            DesktopIconKind.Unknown,
            new PixelPoint(0, 0));
    }
}
