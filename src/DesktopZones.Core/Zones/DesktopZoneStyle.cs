namespace DesktopZones.Core.Zones;

/// <summary>
/// 区域视觉样式。标题栏高度和边框厚度会参与内容区计算。
/// </summary>
public sealed record DesktopZoneStyle
{
    public DesktopZoneStyle(
        string theme = "glass-dark",
        uint accentColorArgb = 0xFF4F8EF7,
        double backgroundOpacity = 0.16,
        double borderOpacity = 0.55,
        double cornerRadius = 12,
        int borderThickness = 1,
        int titleBarHeight = 32)
    {
        if (string.IsNullOrWhiteSpace(theme))
        {
            throw new ArgumentException("区域主题不能为空。", nameof(theme));
        }

        if (!double.IsFinite(backgroundOpacity) || backgroundOpacity < 0 || backgroundOpacity > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(backgroundOpacity), "背景透明度必须在 0 到 1 之间。");
        }

        if (!double.IsFinite(borderOpacity) || borderOpacity < 0 || borderOpacity > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(borderOpacity), "边框透明度必须在 0 到 1 之间。");
        }

        if (!double.IsFinite(cornerRadius) || cornerRadius < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(cornerRadius), "圆角半径必须是大于等于零的有限数值。");
        }

        if (borderThickness < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(borderThickness), "边框厚度不能为负数。");
        }

        if (titleBarHeight < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(titleBarHeight), "标题栏高度不能为负数。");
        }

        Theme = theme.Trim();
        AccentColorArgb = accentColorArgb;
        BackgroundOpacity = backgroundOpacity;
        BorderOpacity = borderOpacity;
        CornerRadius = cornerRadius;
        BorderThickness = borderThickness;
        TitleBarHeight = titleBarHeight;
    }

    public string Theme { get; }

    public uint AccentColorArgb { get; }

    public double BackgroundOpacity { get; }

    public double BorderOpacity { get; }

    public double CornerRadius { get; }

    public int BorderThickness { get; }

    public int TitleBarHeight { get; }
}
