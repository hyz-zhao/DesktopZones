using DesktopZones.Core.Desktop;

namespace DesktopZones.Shell;

/// <summary>
/// 通过 Windows Shell 的只读 COM 接口读取当前桌面视图和图标布局。
/// </summary>
public sealed class ShellDesktopSnapshotReader
{
    /// <summary>
    /// 读取当前桌面快照。该操作不会移动、选择或修改任何图标和文件。
    /// </summary>
    public DesktopSnapshot Read()
    {
        using var session = ShellDesktopViewSession.Open();
        return session.ReadSnapshot();
    }

    /// <summary>只读取视图标志和 QueryInterface 结果；不调用隐藏、过滤或删除方法。</summary>
    public DesktopIconVisibilityCapabilities ReadVisibilityCapabilities()
    {
        using var session = ShellDesktopViewSession.Open();
        return session.ReadVisibilityCapabilities();
    }
}
