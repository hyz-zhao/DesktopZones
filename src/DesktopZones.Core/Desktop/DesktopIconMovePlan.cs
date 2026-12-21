namespace DesktopZones.Core.Desktop;

/// <summary>
/// 已完成身份、坐标和自动排列校验的图标移动计划。
/// </summary>
public sealed record DesktopIconMovePlan(
    long DesktopWindowHandle,
    IReadOnlyList<DesktopIconMove> Moves);