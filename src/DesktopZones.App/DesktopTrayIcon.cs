using System.Drawing;
using Forms = System.Windows.Forms;

namespace DesktopZones.App;

internal sealed class DesktopTrayIcon : IDisposable
{
    private readonly Forms.ContextMenuStrip _menu = new();
    private readonly Forms.NotifyIcon _icon = new();

    public DesktopTrayIcon(Action manage, Action toggleBoxes, Action exit, Func<(bool CanToggle, bool BoxesVisible)> getState)
    {
        try
        {
            _menu.Items.Add("管理区域", null, (_, _) => manage());
            var toggle = _menu.Items.Add("隐藏桌面收纳框", null, (_, _) => toggleBoxes());
            _menu.Items.Add(new Forms.ToolStripSeparator());
            _menu.Items.Add("退出 DesktopZones", null, (_, _) => exit());
            _menu.Opening += (_, _) =>
            {
                var (canToggle, boxesVisible) = getState();
                toggle.Enabled = canToggle;
                toggle.Text = boxesVisible ? "隐藏桌面收纳框" : "显示桌面收纳框";
            };
            _icon.Icon = SystemIcons.Application;
            _icon.Text = "DesktopZones · 桌面收纳";
            _icon.ContextMenuStrip = _menu;
            _icon.DoubleClick += (_, _) => manage();
            _icon.Visible = true;
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        _icon.Dispose();
        _menu.Dispose();
    }
}
