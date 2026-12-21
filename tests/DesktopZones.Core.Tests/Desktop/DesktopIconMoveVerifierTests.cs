using DesktopZones.Core.Desktop;
using DesktopZones.Core.Geometry;

namespace DesktopZones.Core.Tests.Desktop;

public sealed class DesktopIconMoveVerifierTests
{
    [Fact]
    public void Verify_ReturnsEmpty_WhenAllTargetPositionsMatch()
    {
        var snapshot = CreateSnapshot(
            [CreateIcon(0, @"C:\Desktop\A.lnk", new PixelPoint(-10, -20))]);
        var moves = new[]
        {
            new DesktopIconMove(
                0,
                @"path:C:\DESKTOP\A.LNK",
                new PixelPoint(1, 2),
                new PixelPoint(-10, -20)),
        };

        var mismatches = DesktopIconMoveVerifier.Verify(snapshot, moves);

        Assert.Empty(mismatches);
    }

    [Fact]
    public void Verify_ReportsActualPositionMismatch()
    {
        var snapshot = CreateSnapshot(
            [CreateIcon(0, @"C:\Desktop\A.lnk", new PixelPoint(5, 6))]);
        var moves = new[]
        {
            new DesktopIconMove(
                0,
                @"path:C:\DESKTOP\A.LNK",
                new PixelPoint(1, 2),
                new PixelPoint(7, 8)),
        };

        var mismatch = Assert.Single(DesktopIconMoveVerifier.Verify(snapshot, moves));

        Assert.Equal(new PixelPoint(7, 8), mismatch.ExpectedPosition);
        Assert.Equal(new PixelPoint(5, 6), mismatch.ActualPosition);
        Assert.Contains("不一致", mismatch.Reason);
    }

    [Fact]
    public void Verify_ReportsMissingAmbiguousAndUnavailablePositions()
    {
        var snapshot = CreateSnapshot(
            [
                CreateIcon(0, displayName: "重复", position: new PixelPoint(0, 0)),
                CreateIcon(1, displayName: "重复", position: new PixelPoint(10, 10)),
                CreateIcon(2, displayName: "无坐标", positionAvailable: false),
            ]);
        var moves = new[]
        {
            new DesktopIconMove(0, "display:不存在", new PixelPoint(0, 0), new PixelPoint(1, 1)),
            new DesktopIconMove(1, "display:重复", new PixelPoint(0, 0), new PixelPoint(2, 2)),
            new DesktopIconMove(2, "display:无坐标", new PixelPoint(0, 0), new PixelPoint(3, 3)),
        };

        var mismatches = DesktopIconMoveVerifier.Verify(snapshot, moves);

        Assert.Equal(3, mismatches.Count);
        Assert.Null(mismatches[0].ActualPosition);
        Assert.Contains("未在当前桌面找到", mismatches[0].Reason);
        Assert.Contains("多个相同身份", mismatches[1].Reason);
        Assert.Contains("位置不可用", mismatches[2].Reason);
    }

    private static DesktopSnapshot CreateSnapshot(IReadOnlyList<DesktopIcon> icons)
    {
        return new DesktopSnapshot(
            DesktopWindowHandle: 0x1234,
            ItemCount: icons.Count,
            ViewMode: 1,
            Spacing: new PixelSize(96, 100),
            DefaultSpacing: new PixelSize(96, 49),
            AutoArrange: false,
            FolderFlags: 0x40200224,
            Icons: icons,
            Warnings: Array.Empty<string>());
    }

    private static DesktopIcon CreateIcon(
        int index,
        string? fileSystemPath = null,
        PixelPoint? position = null,
        string? displayName = null,
        bool positionAvailable = true)
    {
        return new DesktopIcon(
            index,
            displayName ?? "Item",
            null,
            fileSystemPath,
            null,
            DesktopIconKind.Unknown,
            position ?? new PixelPoint(0, 0),
            positionAvailable);
    }
}