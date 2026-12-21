using DesktopZones.Core.Desktop;
using DesktopZones.Core.Geometry;
using DesktopZones.Core.Zones;

namespace DesktopZones.Core.Tests.Zones;

public sealed class DesktopZoneLayoutEngineTests
{
    private static readonly DesktopZoneMonitor DefaultMonitor = new(
        "DISPLAY1",
        new PixelRect(0, 0, 1000, 1000),
        new PixelRect(0, 0, 1000, 1000),
        isPrimary: true);

    [Fact]
    public void CreatePlan_RowDirection_FillsColumnsBeforeRows()
    {
        var icons = new[]
        {
            CreateIcon(0, "A", @"C:\Desktop\A.lnk"),
            CreateIcon(1, "B", @"C:\Desktop\B.lnk"),
            CreateIcon(2, "C", @"C:\Desktop\C.lnk"),
            CreateIcon(3, "D", @"C:\Desktop\D.lnk"),
            CreateIcon(4, "E", @"C:\Desktop\E.lnk"),
        };
        var workspace = CreateWorkspace(
            new NormalizedRect(0, 0, 0.35, 0.25),
            DesktopZoneLayoutDirection.Row,
            icons.Select(DesktopIconIdentityResolver.Resolve).ToArray());
        var snapshot = CreateSnapshot(icons, new PixelSize(100, 100));

        var plan = DesktopZoneLayoutEngine.CreatePlan(snapshot, [DefaultMonitor], workspace);

        var zone = Assert.Single(plan.Zones);
        Assert.Equal(new PixelRect(0, 0, 350, 250), zone.ZoneBounds);
        Assert.Equal(new PixelRect(0, 0, 350, 250), zone.ContentBounds);
        Assert.Equal(3, zone.Columns);
        Assert.Equal(2, zone.Rows);
        Assert.Equal(6, zone.Capacity);
        Assert.Equal(5, zone.PlacedCount);
        Assert.Equal(0, zone.OverflowCount);
        Assert.Equal(
            [
                new PixelPoint(0, 0),
                new PixelPoint(100, 0),
                new PixelPoint(200, 0),
                new PixelPoint(0, 100),
                new PixelPoint(100, 100),
            ],
            plan.Placements.Select(placement => placement.TargetPosition));
        Assert.Equal(
            [
                "path:C:\\DESKTOP\\A.LNK",
                "path:C:\\DESKTOP\\B.LNK",
                "path:C:\\DESKTOP\\C.LNK",
                "path:C:\\DESKTOP\\D.LNK",
                "path:C:\\DESKTOP\\E.LNK",
            ],
            plan.ToMoveRequests().Select(request => request.IconIdentity));
    }

    [Fact]
    public void CreatePlan_ColumnDirection_FillsRowsBeforeColumns()
    {
        var icons = new[]
        {
            CreateIcon(0, "A", @"C:\Desktop\A.lnk"),
            CreateIcon(1, "B", @"C:\Desktop\B.lnk"),
            CreateIcon(2, "C", @"C:\Desktop\C.lnk"),
            CreateIcon(3, "D", @"C:\Desktop\D.lnk"),
            CreateIcon(4, "E", @"C:\Desktop\E.lnk"),
        };
        var workspace = CreateWorkspace(
            new NormalizedRect(0, 0, 0.35, 0.25),
            DesktopZoneLayoutDirection.Column,
            icons.Select(DesktopIconIdentityResolver.Resolve).ToArray());
        var snapshot = CreateSnapshot(icons, new PixelSize(100, 100));

        var plan = DesktopZoneLayoutEngine.CreatePlan(snapshot, [DefaultMonitor], workspace);

        Assert.Equal(
            [
                new PixelPoint(0, 0),
                new PixelPoint(0, 100),
                new PixelPoint(100, 0),
                new PixelPoint(100, 100),
                new PixelPoint(200, 0),
            ],
            plan.Placements.Select(placement => placement.TargetPosition));
    }

    [Fact]
    public void CreatePlan_DeductsBorderTitleBarAndPaddingFromContentArea()
    {
        var icon = CreateIcon(0, "A", @"C:\Desktop\A.lnk");
        var identity = DesktopIconIdentityResolver.Resolve(icon);
        var style = new DesktopZoneStyle(borderThickness: 2, titleBarHeight: 30);
        var layout = new DesktopZoneLayoutOptions(padding: 10);
        var workspace = CreateWorkspace(
            new NormalizedRect(0.1, 0.1, 0.7, 0.7),
            layout,
            style,
            [identity]);
        var snapshot = CreateSnapshot([icon], new PixelSize(100, 100));

        var plan = DesktopZoneLayoutEngine.CreatePlan(snapshot, [DefaultMonitor], workspace);

        var zone = Assert.Single(plan.Zones);
        Assert.Equal(new PixelRect(100, 100, 700, 700), zone.ZoneBounds);
        Assert.Equal(new PixelRect(112, 142, 676, 646), zone.ContentBounds);
        Assert.Equal(6, zone.Columns);
        Assert.Equal(6, zone.Rows);
        Assert.Equal(36, zone.Capacity);
        Assert.Equal(new PixelPoint(112, 142), Assert.Single(plan.Placements).TargetPosition);
    }

    [Fact]
    public void CreatePlan_UsesSnapshotSpacingInsteadOfDefaultSpacing()
    {
        var icon = CreateIcon(0, "A", @"C:\Desktop\A.lnk");
        var identity = DesktopIconIdentityResolver.Resolve(icon);
        var workspace = CreateWorkspace(
            new NormalizedRect(0, 0, 0.3, 0.25),
            DesktopZoneLayoutDirection.Row,
            [identity]);

        var actualSpacingPlan = DesktopZoneLayoutEngine.CreatePlan(
            CreateSnapshot([icon], new PixelSize(76, 100), new PixelSize(96, 49)),
            [DefaultMonitor],
            workspace);
        var defaultSpacingPlan = DesktopZoneLayoutEngine.CreatePlan(
            CreateSnapshot([icon], new PixelSize(96, 49), new PixelSize(96, 49)),
            [DefaultMonitor],
            workspace);

        var actualZone = Assert.Single(actualSpacingPlan.Zones);
        Assert.Equal(new PixelSize(76, 100), actualSpacingPlan.IconSpacing);
        Assert.Equal(3, actualZone.Columns);
        Assert.Equal(2, actualZone.Rows);
        Assert.Equal(6, actualZone.Capacity);

        var defaultZone = Assert.Single(defaultSpacingPlan.Zones);
        Assert.Equal(3, defaultZone.Columns);
        Assert.Equal(5, defaultZone.Rows);
        Assert.Equal(15, defaultZone.Capacity);
    }

    [Fact]
    public void CreatePlan_ReportsOverflowWithoutHidingIcons()
    {
        var icons = new[]
        {
            CreateIcon(0, "A", @"C:\Desktop\A.lnk"),
            CreateIcon(1, "B", @"C:\Desktop\B.lnk"),
            CreateIcon(2, "C", @"C:\Desktop\C.lnk"),
        };
        var identities = icons.Select(DesktopIconIdentityResolver.Resolve).ToArray();
        var workspace = CreateWorkspace(
            new NormalizedRect(0, 0, 0.2, 0.1),
            DesktopZoneLayoutDirection.Row,
            identities);
        var snapshot = CreateSnapshot(icons, new PixelSize(100, 100));

        var plan = DesktopZoneLayoutEngine.CreatePlan(snapshot, [DefaultMonitor], workspace);

        var zone = Assert.Single(plan.Zones);
        Assert.Equal(2, zone.Capacity);
        Assert.Equal(3, zone.ConfiguredIconCount);
        Assert.Equal(3, zone.ResolvedIconCount);
        Assert.Equal(2, zone.PlacedCount);
        Assert.Equal(1, zone.OverflowCount);
        var overflow = Assert.Single(plan.Overflow);
        Assert.Equal(identities[2], overflow.IconIdentity);
        Assert.Equal(2, overflow.Order);
        Assert.Contains(
            plan.Diagnostics,
            diagnostic => diagnostic.Code == DesktopZoneLayoutDiagnosticCode.ZoneCapacityExceeded);
    }

    [Fact]
    public void CreatePlan_SupportsNegativeCoordinateMonitor()
    {
        var monitor = new DesktopZoneMonitor(
            "DISPLAY1",
            new PixelRect(-1920, -135, 1920, 1080),
            new PixelRect(-1920, -135, 1920, 1080));
        var icons = new[]
        {
            CreateIcon(0, "A", @"C:\Desktop\A.lnk"),
            CreateIcon(1, "B", @"C:\Desktop\B.lnk"),
        };
        var workspace = CreateWorkspace(
            new NormalizedRect(0.25, 0.25, 0.5, 0.5),
            DesktopZoneLayoutDirection.Row,
            icons.Select(DesktopIconIdentityResolver.Resolve).ToArray());
        var snapshot = CreateSnapshot(icons, new PixelSize(100, 100));

        var plan = DesktopZoneLayoutEngine.CreatePlan(snapshot, [monitor], workspace);

        var zone = Assert.Single(plan.Zones);
        Assert.Equal(new PixelRect(-1440, 135, 960, 540), zone.ZoneBounds);
        Assert.Equal(new PixelRect(-1440, 135, 960, 540), zone.ContentBounds);
        Assert.Equal(9, zone.Columns);
        Assert.Equal(5, zone.Rows);
        Assert.Equal(new PixelPoint(-1440, 135), plan.Placements[0].TargetPosition);
        Assert.Equal(new PixelPoint(-1340, 135), plan.Placements[1].TargetPosition);
    }

    [Fact]
    public void CreatePlan_ClipsToWorkArea_AndReportsPartialOverlap()
    {
        var monitor = new DesktopZoneMonitor(
            "DISPLAY1",
            new PixelRect(0, 0, 1000, 1000),
            new PixelRect(0, 0, 1000, 800));
        var icon = CreateIcon(0, "A", @"C:\Desktop\A.lnk");
        var identity = DesktopIconIdentityResolver.Resolve(icon);
        var workspace = CreateWorkspace(
            new NormalizedRect(0, 0.75, 1, 0.25),
            DesktopZoneLayoutDirection.Row,
            [identity]);
        var snapshot = CreateSnapshot([icon], new PixelSize(100, 100));

        var plan = DesktopZoneLayoutEngine.CreatePlan(snapshot, [monitor], workspace);

        var zone = Assert.Single(plan.Zones);
        Assert.Equal(new PixelRect(0, 750, 1000, 250), zone.ZoneBounds);
        Assert.Equal(new PixelRect(0, 750, 1000, 50), zone.ContentBounds);
        Assert.Equal(10, zone.Columns);
        Assert.Equal(0, zone.Rows);
        Assert.Equal(0, zone.Capacity);
        Assert.Equal(1, zone.OverflowCount);
        Assert.Contains(
            plan.Diagnostics,
            diagnostic => diagnostic.Code == DesktopZoneLayoutDiagnosticCode.ZonePartiallyOutsideWorkArea);
        Assert.Contains(
            plan.Diagnostics,
            diagnostic => diagnostic.Code == DesktopZoneLayoutDiagnosticCode.ContentAreaEmpty);
        Assert.Contains(
            plan.Diagnostics,
            diagnostic => diagnostic.Code == DesktopZoneLayoutDiagnosticCode.ZoneCapacityExceeded);
    }

    [Fact]
    public void CreatePlan_ReportsZoneOutsideMonitor_AndReturnsOverflow()
    {
        var icon = CreateIcon(0, "A", @"C:\Desktop\A.lnk");
        var identity = DesktopIconIdentityResolver.Resolve(icon);
        var workspace = CreateWorkspace(
            new NormalizedRect(1.1, 0.1, 0.2, 0.2),
            DesktopZoneLayoutDirection.Row,
            [identity]);
        var snapshot = CreateSnapshot([icon], new PixelSize(100, 100));

        var plan = DesktopZoneLayoutEngine.CreatePlan(snapshot, [DefaultMonitor], workspace);

        var zone = Assert.Single(plan.Zones);
        Assert.Equal(new PixelRect(1100, 100, 200, 200), zone.ZoneBounds);
        Assert.Null(zone.ContentBounds);
        Assert.Equal(0, zone.Capacity);
        Assert.Equal(1, zone.OverflowCount);
        Assert.Contains(
            plan.Diagnostics,
            diagnostic => diagnostic.Code == DesktopZoneLayoutDiagnosticCode.ZoneOutsideMonitor);
    }

    [Fact]
    public void CreatePlan_ReportsMissingMonitor_AndReturnsOverflow()
    {
        var icon = CreateIcon(0, "A", @"C:\Desktop\A.lnk");
        var identity = DesktopIconIdentityResolver.Resolve(icon);
        var workspace = CreateWorkspace(
            "DISPLAY-MISSING",
            new NormalizedRect(0.1, 0.1, 0.4, 0.4),
            DesktopZoneLayoutDirection.Row,
            [identity]);
        var snapshot = CreateSnapshot([icon], new PixelSize(100, 100));

        var plan = DesktopZoneLayoutEngine.CreatePlan(snapshot, [DefaultMonitor], workspace);

        var zone = Assert.Single(plan.Zones);
        Assert.Null(zone.ZoneBounds);
        Assert.Null(zone.ContentBounds);
        Assert.Equal(1, zone.OverflowCount);
        Assert.Contains(
            plan.Diagnostics,
            diagnostic => diagnostic.Code == DesktopZoneLayoutDiagnosticCode.MonitorNotFound);
    }

    [Fact]
    public void CreatePlan_ReportsMissingAndAmbiguousIcons()
    {
        var valid = CreateIcon(0, "有效", @"C:\Desktop\valid.lnk");
        var ambiguousFirst = CreateIcon(1, "重复");
        var ambiguousSecond = CreateIcon(2, "重复");
        var validIdentity = DesktopIconIdentityResolver.Resolve(valid);
        const string ambiguousIdentity = "display:重复";
        const string missingIdentity = @"path:C:\DESKTOP\MISSING.LNK";
        var workspace = CreateWorkspace(
            new NormalizedRect(0, 0, 0.4, 0.4),
            DesktopZoneLayoutDirection.Row,
            [validIdentity, missingIdentity, ambiguousIdentity]);
        var snapshot = CreateSnapshot(
            [valid, ambiguousFirst, ambiguousSecond],
            new PixelSize(100, 100));

        var plan = DesktopZoneLayoutEngine.CreatePlan(snapshot, [DefaultMonitor], workspace);

        var zone = Assert.Single(plan.Zones);
        Assert.Equal(3, zone.ConfiguredIconCount);
        Assert.Equal(1, zone.ResolvedIconCount);
        Assert.Equal(1, zone.PlacedCount);
        Assert.Equal(validIdentity, Assert.Single(plan.Placements).IconIdentity);
        Assert.Contains(
            plan.Diagnostics,
            diagnostic => diagnostic.Code == DesktopZoneLayoutDiagnosticCode.IconNotFound
                && diagnostic.IconIdentity == missingIdentity);
        Assert.Contains(
            plan.Diagnostics,
            diagnostic => diagnostic.Code == DesktopZoneLayoutDiagnosticCode.AmbiguousIconIdentity
                && diagnostic.IconIdentity == ambiguousIdentity);
    }

    [Fact]
    public void CreatePlan_SortsByDisplayNameDeterministically()
    {
        var icons = new[]
        {
            CreateIcon(0, "beta", @"C:\Desktop\beta.lnk"),
            CreateIcon(1, "Alpha", @"C:\Desktop\a1.lnk"),
            CreateIcon(2, "alpha", @"C:\Desktop\a2.lnk"),
            CreateIcon(3, "Gamma", @"C:\Desktop\gamma.lnk"),
        };
        var byIdentity = icons.ToDictionary(DesktopIconIdentityResolver.Resolve);
        var manualOrder = new[]
        {
            DesktopIconIdentityResolver.Resolve(icons[0]),
            DesktopIconIdentityResolver.Resolve(icons[3]),
            DesktopIconIdentityResolver.Resolve(icons[2]),
            DesktopIconIdentityResolver.Resolve(icons[1]),
        };
        var workspace = CreateWorkspace(
            new NormalizedRect(0, 0, 0.8, 0.8),
            new DesktopZoneLayoutOptions(
                DesktopZoneLayoutDirection.Row,
                DesktopZoneSortMode.DisplayName,
                padding: 0),
            new DesktopZoneStyle(borderThickness: 0, titleBarHeight: 0),
            manualOrder);
        var snapshot = CreateSnapshot(icons, new PixelSize(100, 100));

        var firstPlan = DesktopZoneLayoutEngine.CreatePlan(snapshot, [DefaultMonitor], workspace);
        var secondPlan = DesktopZoneLayoutEngine.CreatePlan(snapshot, [DefaultMonitor], workspace);

        var expectedNames = new[] { "Alpha", "alpha", "beta", "Gamma" };
        Assert.Equal(
            expectedNames,
            firstPlan.Placements.Select(placement => byIdentity[placement.IconIdentity].DisplayName));
        Assert.Equal(
            firstPlan.Placements.Select(placement => placement.IconIdentity),
            secondPlan.Placements.Select(placement => placement.IconIdentity));
    }

    [Fact]
    public void CreatePlan_SortsByKindThenDisplayName()
    {
        var icons = new[]
        {
            CreateIcon(0, "Zeta", @"C:\Desktop\z.lnk", DesktopIconKind.Shortcut),
            CreateIcon(1, "Alpha", @"C:\Desktop\folder.lnk", DesktopIconKind.Folder),
            CreateIcon(2, "Beta", @"C:\Desktop\file.lnk", DesktopIconKind.File),
            CreateIcon(3, "Alpha", @"C:\Desktop\shortcut.lnk", DesktopIconKind.Shortcut),
        };
        var identities = icons.Select(DesktopIconIdentityResolver.Resolve).ToArray();
        var workspace = CreateWorkspace(
            new NormalizedRect(0, 0, 0.8, 0.8),
            new DesktopZoneLayoutOptions(
                DesktopZoneLayoutDirection.Row,
                DesktopZoneSortMode.Kind,
                padding: 0),
            new DesktopZoneStyle(borderThickness: 0, titleBarHeight: 0),
            [identities[1], identities[3], identities[0], identities[2]]);
        var snapshot = CreateSnapshot(icons, new PixelSize(100, 100));

        var plan = DesktopZoneLayoutEngine.CreatePlan(snapshot, [DefaultMonitor], workspace);

        Assert.Equal(
            [identities[3], identities[0], identities[2], identities[1]],
            plan.Placements.Select(placement => placement.IconIdentity));
    }

    [Fact]
    public void CreatePlan_PreservesManualOrderAcrossRepeatedCalls()
    {
        var icons = new[]
        {
            CreateIcon(0, "A", @"C:\Desktop\A.lnk"),
            CreateIcon(1, "B", @"C:\Desktop\B.lnk"),
            CreateIcon(2, "C", @"C:\Desktop\C.lnk"),
        };
        var identities = icons.Select(DesktopIconIdentityResolver.Resolve).ToArray();
        var workspace = CreateWorkspace(
            new NormalizedRect(0, 0, 0.4, 0.4),
            DesktopZoneLayoutDirection.Row,
            [identities[2], identities[0], identities[1]]);
        var snapshot = CreateSnapshot(icons, new PixelSize(100, 100));

        var firstPlan = DesktopZoneLayoutEngine.CreatePlan(snapshot, [DefaultMonitor], workspace);
        var secondPlan = DesktopZoneLayoutEngine.CreatePlan(snapshot, [DefaultMonitor], workspace);

        Assert.Equal(
            [identities[2], identities[0], identities[1]],
            firstPlan.Placements.Select(placement => placement.IconIdentity));
        Assert.Equal(firstPlan.Placements, secondPlan.Placements);
    }

    [Fact]
    public void CreatePlan_EmptyZone_ReportsCapacityWithoutPlacements()
    {
        var workspace = CreateWorkspace(
            new NormalizedRect(0, 0, 0.3, 0.2),
            DesktopZoneLayoutDirection.Row,
            []);
        var snapshot = CreateSnapshot([], new PixelSize(100, 100));

        var plan = DesktopZoneLayoutEngine.CreatePlan(snapshot, [DefaultMonitor], workspace);

        var zone = Assert.Single(plan.Zones);
        Assert.Equal(3, zone.Columns);
        Assert.Equal(2, zone.Rows);
        Assert.Equal(6, zone.Capacity);
        Assert.Equal(0, zone.PlacedCount);
        Assert.Empty(plan.Placements);
        Assert.Empty(plan.Overflow);
        Assert.Empty(plan.Diagnostics);
    }

    [Fact]
    public void CreatePlan_CollapsedZone_DoesNotPlaceOrReportOverflow()
    {
        var icon = CreateIcon(0, "A", @"C:\Desktop\A.lnk");
        var identity = DesktopIconIdentityResolver.Resolve(icon);
        var zone = new DesktopZone(
            "zone-collapsed",
            "折叠区域",
            DefaultMonitor.Id,
            new NormalizedRect(0, 0, 0.4, 0.4),
            iconIdentities: [identity],
            isCollapsed: true);
        var workspace = new DesktopZoneWorkspace([zone]);
        var snapshot = CreateSnapshot([icon], new PixelSize(100, 100));

        var plan = DesktopZoneLayoutEngine.CreatePlan(snapshot, [DefaultMonitor], workspace);

        var result = Assert.Single(plan.Zones);
        Assert.Equal(0, result.Capacity);
        Assert.Equal(0, result.PlacedCount);
        Assert.Equal(0, result.OverflowCount);
        Assert.Empty(plan.Placements);
        Assert.Empty(plan.Overflow);
        Assert.Contains(
            plan.Diagnostics,
            diagnostic => diagnostic.Code == DesktopZoneLayoutDiagnosticCode.ZoneCollapsed);
    }

    [Fact]
    public void CreatePlan_DoesNotPlaceIconsOutsideZoneAssignments()
    {
        var assigned = CreateIcon(0, "A", @"C:\Desktop\A.lnk");
        var unassigned = CreateIcon(1, "B", @"C:\Desktop\B.lnk");
        var workspace = CreateWorkspace(
            new NormalizedRect(0, 0, 0.4, 0.4),
            DesktopZoneLayoutDirection.Row,
            [DesktopIconIdentityResolver.Resolve(assigned)]);
        var snapshot = CreateSnapshot([assigned, unassigned], new PixelSize(100, 100));

        var plan = DesktopZoneLayoutEngine.CreatePlan(snapshot, [DefaultMonitor], workspace);

        Assert.Equal(
            [DesktopIconIdentityResolver.Resolve(assigned)],
            plan.Placements.Select(placement => placement.IconIdentity));
    }

    [Fact]
    public void CreatePlan_RejectsDuplicateIconAssignmentAcrossZones()
    {
        var icon = CreateIcon(0, "A", @"C:\Desktop\A.lnk");
        var identity = DesktopIconIdentityResolver.Resolve(icon);
        var bounds = new NormalizedRect(0, 0, 0.4, 0.4);
        var zones = new[]
        {
            new DesktopZone("zone-1", "一", DefaultMonitor.Id, bounds, iconIdentities: [identity]),
            new DesktopZone("zone-2", "二", DefaultMonitor.Id, bounds, iconIdentities: [identity]),
        };
        var snapshot = CreateSnapshot([icon], new PixelSize(100, 100));

        var exception = Assert.Throws<DesktopZoneLayoutException>(
            () => DesktopZoneLayoutEngine.CreatePlan(snapshot, [DefaultMonitor], zones));

        Assert.Equal(DesktopZoneLayoutErrorCode.DuplicateIconAssignment, exception.Code);
        Assert.Equal(identity, exception.IconIdentity);
    }

    [Fact]
    public void CreatePlan_RejectsMissingOrInvalidIconSpacing()
    {
        var snapshotWithoutSpacing = CreateSnapshot([], spacing: null);
        var snapshotWithInvalidSpacing = CreateSnapshot([], new PixelSize(0, 100));

        var missingException = Assert.Throws<DesktopZoneLayoutException>(
            () => DesktopZoneLayoutEngine.CreatePlan(
                snapshotWithoutSpacing,
                [DefaultMonitor],
                Array.Empty<DesktopZone>()));
        var invalidException = Assert.Throws<DesktopZoneLayoutException>(
            () => DesktopZoneLayoutEngine.CreatePlan(
                snapshotWithInvalidSpacing,
                [DefaultMonitor],
                Array.Empty<DesktopZone>()));

        Assert.Equal(DesktopZoneLayoutErrorCode.IconSpacingUnavailable, missingException.Code);
        Assert.Equal(DesktopZoneLayoutErrorCode.InvalidIconSpacing, invalidException.Code);
    }

    private static DesktopZoneWorkspace CreateWorkspace(
        NormalizedRect bounds,
        DesktopZoneLayoutDirection direction,
        IReadOnlyList<string> iconIdentities)
    {
        return CreateWorkspace(
            bounds,
            new DesktopZoneLayoutOptions(direction, DesktopZoneSortMode.Manual, padding: 0),
            new DesktopZoneStyle(borderThickness: 0, titleBarHeight: 0),
            iconIdentities);
    }

    private static DesktopZoneWorkspace CreateWorkspace(
        NormalizedRect bounds,
        DesktopZoneLayoutOptions layout,
        DesktopZoneStyle style,
        IReadOnlyList<string> iconIdentities)
    {
        return CreateWorkspace("DISPLAY1", bounds, layout, style, iconIdentities);
    }

    private static DesktopZoneWorkspace CreateWorkspace(
        string monitorId,
        NormalizedRect bounds,
        DesktopZoneLayoutDirection direction,
        IReadOnlyList<string> iconIdentities)
    {
        return CreateWorkspace(
            monitorId,
            bounds,
            new DesktopZoneLayoutOptions(direction, DesktopZoneSortMode.Manual, padding: 0),
            new DesktopZoneStyle(borderThickness: 0, titleBarHeight: 0),
            iconIdentities);
    }

    private static DesktopZoneWorkspace CreateWorkspace(
        string monitorId,
        NormalizedRect bounds,
        DesktopZoneLayoutOptions layout,
        DesktopZoneStyle style,
        IReadOnlyList<string> iconIdentities)
    {
        var zone = new DesktopZone(
            "zone-test",
            "测试区域",
            monitorId,
            bounds,
            style,
            layout,
            iconIdentities);
        return new DesktopZoneWorkspace([zone]);
    }

    private static DesktopSnapshot CreateSnapshot(
        IReadOnlyList<DesktopIcon> icons,
        PixelSize? spacing,
        PixelSize? defaultSpacing = null)
    {
        return new DesktopSnapshot(
            DesktopWindowHandle: 0x1234,
            ItemCount: icons.Count,
            ViewMode: 1,
            Spacing: spacing,
            DefaultSpacing: defaultSpacing ?? new PixelSize(96, 49),
            AutoArrange: false,
            FolderFlags: 0x40200224,
            Icons: icons,
            Warnings: Array.Empty<string>());
    }

    private static DesktopIcon CreateIcon(
        int index,
        string displayName,
        string? fileSystemPath = null,
        DesktopIconKind kind = DesktopIconKind.Unknown)
    {
        return new DesktopIcon(
            index,
            displayName,
            ParsingName: null,
            FileSystemPath: fileSystemPath,
            ItemId: null,
            kind,
            new PixelPoint(0, 0));
    }
}
