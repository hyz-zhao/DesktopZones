using DesktopZones.Core.Desktop;
using DesktopZones.Core.Geometry;

namespace DesktopZones.Core.Tests.Desktop;

public sealed class DesktopIconMovePlannerTests
{
    [Fact]
    public void CreatePlan_ResolvesStableIdentity_AndAllowsNegativeTargetInNegativeArea()
    {
        var icon = CreateIcon(
            index: 3,
            fileSystemPath: @"C:\Users\Demo\Desktop\Work.lnk",
            position: new PixelPoint(14, 137));
        var snapshot = CreateSnapshot(autoArrange: false, icons: [icon], itemCount: 4);
        var request = new DesktopIconMoveRequest(
            @"path:C:\USERS\DEMO\DESKTOP\WORK.LNK",
            new PixelPoint(-120, -80));
        var allowedArea = new PixelRect(-200, -150, 300, 300);

        var plan = DesktopIconMovePlanner.CreatePlan(snapshot, [request], [allowedArea]);

        var move = Assert.Single(plan.Moves);
        Assert.Equal(snapshot.DesktopWindowHandle, plan.DesktopWindowHandle);
        Assert.Equal(3, move.SourceIndex);
        Assert.Equal(request.IconIdentity, move.IconIdentity);
        Assert.Equal(new PixelPoint(14, 137), move.SourcePosition);
        Assert.Equal(new PixelPoint(-120, -80), move.TargetPosition);
    }

    [Fact]
    public void CreatePlan_RejectsAutoArrangeEnabled()
    {
        var icon = CreateIcon(index: 0, displayName: "Work");
        var snapshot = CreateSnapshot(autoArrange: true, icons: [icon]);
        var request = new DesktopIconMoveRequest("display:Work", new PixelPoint(10, 20));

        var exception = Assert.Throws<DesktopIconMovePlanException>(
            () => DesktopIconMovePlanner.CreatePlan(snapshot, [request]));

        Assert.Equal(DesktopIconMovePlanErrorCode.AutoArrangeEnabled, exception.Code);
    }

    [Fact]
    public void CreatePlan_RejectsUnknownAutoArrangeState()
    {
        var icon = CreateIcon(index: 0, displayName: "Work");
        var snapshot = CreateSnapshot(autoArrange: null, icons: [icon]);
        var request = new DesktopIconMoveRequest("display:Work", new PixelPoint(10, 20));

        var exception = Assert.Throws<DesktopIconMovePlanException>(
            () => DesktopIconMovePlanner.CreatePlan(snapshot, [request]));

        Assert.Equal(DesktopIconMovePlanErrorCode.AutoArrangeStateUnknown, exception.Code);
    }

    [Fact]
    public void CreatePlan_RejectsEmptyRequests()
    {
        var snapshot = CreateSnapshot(autoArrange: false, icons: []);

        var exception = Assert.Throws<DesktopIconMovePlanException>(
            () => DesktopIconMovePlanner.CreatePlan(snapshot, []));

        Assert.Equal(DesktopIconMovePlanErrorCode.EmptyRequests, exception.Code);
    }

    [Fact]
    public void CreatePlan_RejectsDuplicateRequestIdentity()
    {
        var icon = CreateIcon(index: 0, displayName: "Work");
        var snapshot = CreateSnapshot(autoArrange: false, icons: [icon]);
        var requests = new[]
        {
            new DesktopIconMoveRequest("display:Work", new PixelPoint(10, 20)),
            new DesktopIconMoveRequest("display:Work", new PixelPoint(30, 40)),
        };

        var exception = Assert.Throws<DesktopIconMovePlanException>(
            () => DesktopIconMovePlanner.CreatePlan(snapshot, requests));

        Assert.Equal(DesktopIconMovePlanErrorCode.DuplicateRequestIdentity, exception.Code);
    }

    [Fact]
    public void CreatePlan_RejectsAmbiguousSnapshotIdentity()
    {
        var icons = new[]
        {
            CreateIcon(index: 0, displayName: "重复"),
            CreateIcon(index: 1, displayName: "重复"),
        };
        var snapshot = CreateSnapshot(autoArrange: false, icons: icons);
        var request = new DesktopIconMoveRequest("display:重复", new PixelPoint(10, 20));

        var exception = Assert.Throws<DesktopIconMovePlanException>(
            () => DesktopIconMovePlanner.CreatePlan(snapshot, [request]));

        Assert.Equal(DesktopIconMovePlanErrorCode.AmbiguousIdentity, exception.Code);
    }

    [Fact]
    public void CreatePlan_RejectsMissingIdentity()
    {
        var icon = CreateIcon(index: 0, fileSystemPath: @"C:\Desktop\A.lnk");
        var snapshot = CreateSnapshot(autoArrange: false, icons: [icon]);
        var request = new DesktopIconMoveRequest(@"path:C:\DESKTOP\B.LNK", new PixelPoint(10, 20));

        var exception = Assert.Throws<DesktopIconMovePlanException>(
            () => DesktopIconMovePlanner.CreatePlan(snapshot, [request]));

        Assert.Equal(DesktopIconMovePlanErrorCode.IconNotFound, exception.Code);
    }

    [Fact]
    public void CreatePlan_RejectsUnavailableSourcePosition()
    {
        var icon = CreateIcon(index: 0, displayName: "Work", positionAvailable: false);
        var snapshot = CreateSnapshot(autoArrange: false, icons: [icon]);
        var request = new DesktopIconMoveRequest("display:Work", new PixelPoint(10, 20));

        var exception = Assert.Throws<DesktopIconMovePlanException>(
            () => DesktopIconMovePlanner.CreatePlan(snapshot, [request]));

        Assert.Equal(DesktopIconMovePlanErrorCode.SourcePositionUnavailable, exception.Code);
    }

    [Fact]
    public void CreatePlan_RejectsInvalidSourceIndex()
    {
        var icon = CreateIcon(index: 2, displayName: "Work");
        var snapshot = CreateSnapshot(autoArrange: false, icons: [icon], itemCount: 1);
        var request = new DesktopIconMoveRequest("display:Work", new PixelPoint(10, 20));

        var exception = Assert.Throws<DesktopIconMovePlanException>(
            () => DesktopIconMovePlanner.CreatePlan(snapshot, [request]));

        Assert.Equal(DesktopIconMovePlanErrorCode.InvalidSourceIndex, exception.Code);
    }

    [Fact]
    public void CreatePlan_RejectsDuplicateSourceIndex()
    {
        var icons = new[]
        {
            CreateIcon(index: 0, fileSystemPath: @"C:\Desktop\A.lnk"),
            CreateIcon(index: 0, fileSystemPath: @"C:\Desktop\B.lnk"),
        };
        var snapshot = CreateSnapshot(autoArrange: false, icons: icons);
        var requests = new[]
        {
            new DesktopIconMoveRequest(@"path:C:\DESKTOP\A.LNK", new PixelPoint(10, 20)),
            new DesktopIconMoveRequest(@"path:C:\DESKTOP\B.LNK", new PixelPoint(30, 40)),
        };

        var exception = Assert.Throws<DesktopIconMovePlanException>(
            () => DesktopIconMovePlanner.CreatePlan(snapshot, requests));

        Assert.Equal(DesktopIconMovePlanErrorCode.DuplicateSourceIndex, exception.Code);
    }

    [Fact]
    public void CreatePlan_RejectsTargetOutsideAllowedAreas()
    {
        var icon = CreateIcon(index: 0, displayName: "Work");
        var snapshot = CreateSnapshot(autoArrange: false, icons: [icon]);
        var request = new DesktopIconMoveRequest("display:Work", new PixelPoint(0, 0));
        var allowedArea = new PixelRect(-100, -100, 50, 50);

        var exception = Assert.Throws<DesktopIconMovePlanException>(
            () => DesktopIconMovePlanner.CreatePlan(snapshot, [request], [allowedArea]));

        Assert.Equal(DesktopIconMovePlanErrorCode.TargetOutsideAllowedAreas, exception.Code);
    }

    [Fact]
    public void CreateRestorePlan_MatchesByIdentity_AndUsesSavedPositions()
    {
        var savedSnapshot = CreateSnapshot(
            autoArrange: false,
            icons:
            [
                CreateIcon(
                    index: 0,
                    fileSystemPath: @"C:\Desktop\A.lnk",
                    position: new PixelPoint(10, 20)),
                CreateIcon(
                    index: 1,
                    parsingName: "::{20D04FE0-3AEA-1069-A2D8-08002B30309D}",
                    position: new PixelPoint(-30, 40)),
            ]);
        var currentSnapshot = CreateSnapshot(
            autoArrange: false,
            icons:
            [
                CreateIcon(
                    index: 0,
                    parsingName: "::{20D04FE0-3AEA-1069-A2D8-08002B30309D}",
                    position: new PixelPoint(500, 500)),
                CreateIcon(
                    index: 1,
                    fileSystemPath: @"C:\Desktop\New.lnk",
                    position: new PixelPoint(550, 550)),
                CreateIcon(
                    index: 2,
                    fileSystemPath: @"C:\Desktop\A.lnk",
                    position: new PixelPoint(600, 600)),
            ]);

        var plan = DesktopIconMovePlanner.CreateRestorePlan(currentSnapshot, savedSnapshot);

        Assert.Equal(2, plan.Moves.Count);
        Assert.Equal(2, plan.Moves[0].SourceIndex);
        Assert.Equal(@"path:C:\DESKTOP\A.LNK", plan.Moves[0].IconIdentity);
        Assert.Equal(new PixelPoint(10, 20), plan.Moves[0].TargetPosition);
        Assert.Equal(0, plan.Moves[1].SourceIndex);
        Assert.Equal("parsing:::{20D04FE0-3AEA-1069-A2D8-08002B30309D}", plan.Moves[1].IconIdentity);
        Assert.Equal(new PixelPoint(-30, 40), plan.Moves[1].TargetPosition);
    }

    [Fact]
    public void CreateRestorePlan_RejectsDuplicateSavedIdentities()
    {
        var savedSnapshot = CreateSnapshot(
            autoArrange: false,
            icons:
            [
                CreateIcon(index: 0, displayName: "重复"),
                CreateIcon(index: 1, displayName: "重复"),
            ]);
        var currentSnapshot = CreateSnapshot(
            autoArrange: false,
            icons: [CreateIcon(index: 0, displayName: "重复")]);

        var exception = Assert.Throws<DesktopIconMovePlanException>(
            () => DesktopIconMovePlanner.CreateRestorePlan(currentSnapshot, savedSnapshot));

        Assert.Equal(DesktopIconMovePlanErrorCode.DuplicateSavedIdentity, exception.Code);
    }

    [Fact]
    public void CreateRestorePlan_RejectsUnavailableSavedPosition()
    {
        var savedSnapshot = CreateSnapshot(
            autoArrange: false,
            icons:
            [
                CreateIcon(index: 0, displayName: "Work", positionAvailable: false),
            ]);
        var currentSnapshot = CreateSnapshot(
            autoArrange: false,
            icons: [CreateIcon(index: 0, displayName: "Work")]);

        var exception = Assert.Throws<DesktopIconMovePlanException>(
            () => DesktopIconMovePlanner.CreateRestorePlan(currentSnapshot, savedSnapshot));

        Assert.Equal(DesktopIconMovePlanErrorCode.SourcePositionUnavailable, exception.Code);
    }

    private static DesktopSnapshot CreateSnapshot(
        bool? autoArrange,
        IReadOnlyList<DesktopIcon> icons,
        int? itemCount = null)
    {
        return new DesktopSnapshot(
            DesktopWindowHandle: 0x1234,
            ItemCount: itemCount ?? icons.Count,
            ViewMode: 1,
            Spacing: new PixelSize(96, 100),
            DefaultSpacing: new PixelSize(96, 49),
            AutoArrange: autoArrange,
            FolderFlags: 0x40200224,
            Icons: icons,
            Warnings: Array.Empty<string>());
    }

    private static DesktopIcon CreateIcon(
        int index,
        string? displayName = null,
        string? parsingName = null,
        string? fileSystemPath = null,
        string? itemId = null,
        PixelPoint? position = null,
        bool positionAvailable = true)
    {
        return new DesktopIcon(
            index,
            displayName ?? "Item",
            parsingName,
            fileSystemPath,
            itemId,
            DesktopIconKind.Unknown,
            position ?? new PixelPoint(0, 0),
            positionAvailable);
    }
}