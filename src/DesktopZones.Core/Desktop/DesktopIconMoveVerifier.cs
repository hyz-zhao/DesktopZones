using DesktopZones.Core.Geometry;

namespace DesktopZones.Core.Desktop;

/// <summary>
/// 写入完成后重新读取桌面快照，按稳定身份核对图标是否位于目标坐标。
/// </summary>
public static class DesktopIconMoveVerifier
{
    public static IReadOnlyList<DesktopIconPositionMismatch> Verify(
        DesktopSnapshot snapshot,
        IReadOnlyList<DesktopIconMove> moves)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(moves);
        ArgumentNullException.ThrowIfNull(snapshot.Icons);

        var iconsByIdentity = new Dictionary<string, List<DesktopIcon>>(StringComparer.Ordinal);
        foreach (var icon in snapshot.Icons)
        {
            var identity = DesktopIconIdentityResolver.Resolve(icon);
            if (!iconsByIdentity.TryGetValue(identity, out var matches))
            {
                matches = [];
                iconsByIdentity.Add(identity, matches);
            }

            matches.Add(icon);
        }

        var mismatches = new List<DesktopIconPositionMismatch>();

        foreach (var move in moves)
        {
            if (!iconsByIdentity.TryGetValue(move.IconIdentity, out var matches)
                || matches.Count == 0)
            {
                mismatches.Add(new DesktopIconPositionMismatch(
                    move.IconIdentity,
                    move.TargetPosition,
                    null,
                    "未在当前桌面找到该图标。"));
                continue;
            }

            if (matches.Count > 1)
            {
                mismatches.Add(new DesktopIconPositionMismatch(
                    move.IconIdentity,
                    move.TargetPosition,
                    null,
                    "当前桌面存在多个相同身份的图标，无法确认位置。"));
                continue;
            }

            var actual = matches[0];
            if (!actual.PositionAvailable)
            {
                mismatches.Add(new DesktopIconPositionMismatch(
                    move.IconIdentity,
                    move.TargetPosition,
                    null,
                    "当前图标位置不可用。"));
                continue;
            }

            if (actual.Position != move.TargetPosition)
            {
                mismatches.Add(new DesktopIconPositionMismatch(
                    move.IconIdentity,
                    move.TargetPosition,
                    actual.Position,
                    "实际位置与目标位置不一致。"));
            }
        }

        return mismatches.AsReadOnly();
    }
}