using DesktopZones.Core.Desktop;
using DesktopZones.Core.Geometry;

namespace DesktopZones.Core.Zones;

/// <summary>
/// 一次确定性区域排版的完整输出。该结果不修改 Shell。
/// </summary>
public sealed record DesktopZoneLayoutPlan(
    PixelSize IconSpacing,
    IReadOnlyList<DesktopZoneLayoutResult> Zones,
    IReadOnlyList<DesktopZoneLayoutPlacement> Placements,
    IReadOnlyList<DesktopZoneLayoutOverflow> Overflow,
    IReadOnlyList<DesktopZoneLayoutDiagnostic> Diagnostics)
{
    public IReadOnlyList<DesktopIconMoveRequest> ToMoveRequests()
    {
        var requests = Placements
            .Select(placement => new DesktopIconMoveRequest(
                placement.IconIdentity,
                placement.TargetPosition))
            .ToArray();

        return Array.AsReadOnly(requests);
    }
}
