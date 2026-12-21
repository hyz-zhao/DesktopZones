using DesktopZones.Core.Geometry;

namespace DesktopZones.Core.Desktop;

/// <summary>
/// 根据快照生成经过安全校验的移动计划。该类型不执行任何 Shell 或文件系统写入。
/// </summary>
public static class DesktopIconMovePlanner
{
    public static DesktopIconMovePlan CreatePlan(
        DesktopSnapshot snapshot,
        IReadOnlyList<DesktopIconMoveRequest> requests,
        IReadOnlyList<PixelRect>? allowedTargetAreas = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(requests);
        ArgumentNullException.ThrowIfNull(snapshot.Icons);

        EnsureAutoArrangeDisabled(snapshot);

        if (requests.Count == 0)
        {
            throw new DesktopIconMovePlanException(
                DesktopIconMovePlanErrorCode.EmptyRequests,
                "移动计划至少需要一个图标。");
        }

        var iconsByIdentity = BuildIdentityIndex(snapshot.Icons);
        var requestIdentities = new HashSet<string>(StringComparer.Ordinal);
        var sourceIndices = new HashSet<int>();
        var moves = new List<DesktopIconMove>(requests.Count);

        foreach (var request in requests)
        {
            if (request is null)
            {
                throw new DesktopIconMovePlanException(
                    DesktopIconMovePlanErrorCode.InvalidIdentity,
                    "移动请求不能为 null。");
            }

            var identity = request.IconIdentity?.Trim();
            if (string.IsNullOrEmpty(identity))
            {
                throw new DesktopIconMovePlanException(
                    DesktopIconMovePlanErrorCode.InvalidIdentity,
                    "移动请求必须提供非空的图标身份。");
            }

            if (!requestIdentities.Add(identity))
            {
                throw new DesktopIconMovePlanException(
                    DesktopIconMovePlanErrorCode.DuplicateRequestIdentity,
                    $"移动请求中重复出现图标身份：{identity}",
                    identity);
            }

            if (!iconsByIdentity.TryGetValue(identity, out var matches))
            {
                throw new DesktopIconMovePlanException(
                    DesktopIconMovePlanErrorCode.IconNotFound,
                    $"当前桌面快照中未找到图标：{identity}",
                    identity);
            }

            if (matches.Count > 1)
            {
                throw new DesktopIconMovePlanException(
                    DesktopIconMovePlanErrorCode.AmbiguousIdentity,
                    $"图标身份不唯一，无法安全移动：{identity}",
                    identity);
            }

            var icon = matches[0];
            if (icon.Index < 0 || icon.Index >= snapshot.ItemCount)
            {
                throw new DesktopIconMovePlanException(
                    DesktopIconMovePlanErrorCode.InvalidSourceIndex,
                    $"图标索引 {icon.Index} 超出当前桌面视图范围（0 到 {snapshot.ItemCount - 1}）。",
                    identity);
            }

            if (!sourceIndices.Add(icon.Index))
            {
                throw new DesktopIconMovePlanException(
                    DesktopIconMovePlanErrorCode.DuplicateSourceIndex,
                    $"移动计划中重复使用图标索引 {icon.Index}。",
                    identity);
            }

            if (!icon.PositionAvailable)
            {
                throw new DesktopIconMovePlanException(
                    DesktopIconMovePlanErrorCode.SourcePositionUnavailable,
                    $"图标“{icon.DisplayName}”的原位置不可用，无法生成可恢复的移动计划。",
                    identity);
            }

            if (allowedTargetAreas is not null
                && !allowedTargetAreas.Any(area => area.Contains(request.TargetPosition)))
            {
                throw new DesktopIconMovePlanException(
                    DesktopIconMovePlanErrorCode.TargetOutsideAllowedAreas,
                    $"目标坐标 ({request.TargetPosition.X}, {request.TargetPosition.Y}) 不在允许的区域内：{identity}",
                    identity);
            }

            moves.Add(new DesktopIconMove(
                icon.Index,
                identity,
                icon.Position,
                request.TargetPosition));
        }

        return new DesktopIconMovePlan(snapshot.DesktopWindowHandle, moves.AsReadOnly());
    }

    /// <summary>
    /// 根据已保存的快照生成恢复计划。恢复时按稳定身份重新匹配当前图标，不复用旧索引或旧 PIDL。
    /// </summary>
    public static DesktopIconMovePlan CreateRestorePlan(
        DesktopSnapshot currentSnapshot,
        DesktopSnapshot savedSnapshot,
        IReadOnlyList<PixelRect>? allowedTargetAreas = null)
    {
        ArgumentNullException.ThrowIfNull(currentSnapshot);
        ArgumentNullException.ThrowIfNull(savedSnapshot);
        ArgumentNullException.ThrowIfNull(savedSnapshot.Icons);

        if (savedSnapshot.Icons.Count == 0)
        {
            throw new DesktopIconMovePlanException(
                DesktopIconMovePlanErrorCode.EmptyRequests,
                "恢复快照中没有可恢复的桌面图标。");
        }

        var seenIdentities = new HashSet<string>(StringComparer.Ordinal);
        var requests = new List<DesktopIconMoveRequest>(savedSnapshot.Icons.Count);

        foreach (var savedIcon in savedSnapshot.Icons)
        {
            var identity = DesktopIconIdentityResolver.Resolve(savedIcon);
            if (!seenIdentities.Add(identity))
            {
                throw new DesktopIconMovePlanException(
                    DesktopIconMovePlanErrorCode.DuplicateSavedIdentity,
                    $"恢复快照中存在重复的图标身份，无法唯一恢复：{identity}",
                    identity);
            }

            if (!savedIcon.PositionAvailable)
            {
                throw new DesktopIconMovePlanException(
                    DesktopIconMovePlanErrorCode.SourcePositionUnavailable,
                    $"恢复快照中图标“{savedIcon.DisplayName}”的位置不可用，无法恢复。",
                    identity);
            }

            requests.Add(new DesktopIconMoveRequest(identity, savedIcon.Position));
        }

        return CreatePlan(currentSnapshot, requests, allowedTargetAreas);
    }

    private static void EnsureAutoArrangeDisabled(DesktopSnapshot snapshot)
    {
        if (snapshot.AutoArrange is null)
        {
            throw new DesktopIconMovePlanException(
                DesktopIconMovePlanErrorCode.AutoArrangeStateUnknown,
                "无法确认当前桌面的自动排列状态，已拒绝生成移动计划。");
        }

        if (snapshot.AutoArrange.Value)
        {
            throw new DesktopIconMovePlanException(
                DesktopIconMovePlanErrorCode.AutoArrangeEnabled,
                "Windows 桌面的“自动排列图标”已开启，已拒绝移动。请先由用户确认后关闭自动排列。");
        }
    }

    private static Dictionary<string, List<DesktopIcon>> BuildIdentityIndex(
        IReadOnlyList<DesktopIcon> icons)
    {
        var result = new Dictionary<string, List<DesktopIcon>>(StringComparer.Ordinal);

        foreach (var icon in icons)
        {
            if (icon is null)
            {
                throw new ArgumentException("桌面快照包含 null 图标。", nameof(icons));
            }

            var identity = DesktopIconIdentityResolver.Resolve(icon);
            if (!result.TryGetValue(identity, out var matches))
            {
                matches = [];
                result.Add(identity, matches);
            }

            matches.Add(icon);
        }

        return result;
    }
}