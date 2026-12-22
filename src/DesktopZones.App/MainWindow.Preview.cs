using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DesktopZones.Core.Geometry;
using DesktopZones.Core.Zones;

namespace DesktopZones.App;

public partial class MainWindow
{
    private DesktopZone? _dragOriginal;
    private DesktopZone[]? _dragBefore;
    private Point _dragStart;
    private bool _dragResize;

    private void DrawPreview()
    {
        if (!_ready || SelectedMonitor is not { } monitor)
        {
            return;
        }

        PreviewCanvas.Children.Clear();
        PreviewCanvas.Width = monitor.Bounds.Width;
        PreviewCanvas.Height = monitor.Bounds.Height;
        var unit = monitor.Bounds.Width / 1100.0;
        var selectedId = SelectedZone?.Id;
        var workArea = monitor.WorkArea;
        var workBorder = new Border
        {
            Width = workArea.Width,
            Height = workArea.Height,
            BorderBrush = new SolidColorBrush(Color.FromArgb(65, 180, 205, 230)),
            BorderThickness = new Thickness(1.5 * unit),
            IsHitTestVisible = false,
        };
        Canvas.SetLeft(workBorder, workArea.X - monitor.Bounds.X);
        Canvas.SetTop(workBorder, workArea.Y - monitor.Bounds.Y);
        PreviewCanvas.Children.Add(workBorder);

        foreach (var zone in _workspace.Zones.Where(zone => zone.MonitorId == monitor.DeviceName))
        {
            var bounds = zone.Bounds.ToPixelRect(monitor.Bounds);
            var color = AccentColor(zone);
            var border = new Border
            {
                Width = Math.Max(1, bounds.Width),
                Height = Math.Max(1, bounds.Height),
                Background = new SolidColorBrush(Color.FromArgb(45, color.R, color.G, color.B)),
                BorderBrush = new SolidColorBrush(color),
                BorderThickness = new Thickness((zone.Id == selectedId ? 3 : 1.3) * unit),
                CornerRadius = new CornerRadius(12 * unit),
                Cursor = zone.IsLocked ? Cursors.Arrow : Cursors.SizeAll,
                ToolTip = $"{zone.Title} · {zone.IconIdentities.Count} 个图标" + (zone.IsLocked ? " · 已锁定" : " · 拖动移动"),
            };
            border.Child = new TextBlock
            {
                Text = zone.Title + (zone.IsLocked ? "  [锁定]" : ""),
                Foreground = Brushes.White,
                FontWeight = FontWeights.SemiBold,
                FontSize = Math.Max(10, Math.Min(20 * unit, zone.Style.TitleBarHeight * 0.6)),
                Margin = new Thickness(11 * unit, 4, 9 * unit, 0),
                TextTrimming = TextTrimming.CharacterEllipsis,
                IsHitTestVisible = false,
            };
            border.MouseLeftButtonDown += (_, args) => BeginDrag(zone.Id, false, args);
            Canvas.SetLeft(border, bounds.X - monitor.Bounds.X);
            Canvas.SetTop(border, bounds.Y - monitor.Bounds.Y);
            PreviewCanvas.Children.Add(border);

            if (zone.Id == selectedId && !zone.IsLocked)
            {
                var grip = new Border
                {
                    Width = 15 * unit,
                    Height = 15 * unit,
                    Background = new SolidColorBrush(color),
                    CornerRadius = new CornerRadius(3 * unit),
                    Cursor = Cursors.SizeNWSE,
                    ToolTip = "拖动缩放区域",
                };
                grip.MouseLeftButtonDown += (_, args) => BeginDrag(zone.Id, true, args);
                Canvas.SetLeft(grip, bounds.Right - monitor.Bounds.X - 15 * unit);
                Canvas.SetTop(grip, bounds.Bottom - monitor.Bounds.Y - 15 * unit);
                PreviewCanvas.Children.Add(grip);
            }
        }

        if (_plan is null)
        {
            return;
        }

        var icons = _snapshot.Icons.GroupBy(Core.Desktop.DesktopIconIdentityResolver.Resolve)
            .ToDictionary(group => group.Key, group => group.First());
        var visibleZoneIds = _workspace.Zones.Where(zone => zone.MonitorId == monitor.DeviceName)
            .Select(zone => zone.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var placement in _plan.Placements.Where(placement => visibleZoneIds.Contains(placement.ZoneId)))
        {
            if (!icons.TryGetValue(placement.IconIdentity, out var icon))
            {
                continue;
            }

            var panel = new StackPanel
            {
                Width = _plan.IconSpacing.Width * 0.92,
                Height = _plan.IconSpacing.Height * 0.95,
                Background = Brushes.Transparent,
                ToolTip = icon.DisplayName,
            };
            panel.MouseLeftButtonDown += (_, args) => BeginDrag(placement.ZoneId, false, args);
            panel.Children.Add(new Border
            {
                Width = 22 * unit,
                Height = 24 * unit,
                Background = icon.Kind == Core.Desktop.DesktopIconKind.Folder
                    ? new SolidColorBrush(Color.FromRgb(235, 189, 102))
                    : new SolidColorBrush(Color.FromRgb(161, 201, 241)),
                CornerRadius = new CornerRadius(4 * unit),
                Margin = new Thickness(0, 0, 0, 4 * unit),
            });
            panel.Children.Add(new TextBlock
            {
                Text = icon.DisplayName,
                Foreground = Brushes.White,
                FontSize = 17 * unit,
                TextAlignment = TextAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxHeight = 38 * unit,
            });
            Canvas.SetLeft(panel, placement.TargetPosition.X - monitor.Bounds.X);
            Canvas.SetTop(panel, placement.TargetPosition.Y - monitor.Bounds.Y);
            PreviewCanvas.Children.Add(panel);
        }
    }

    private void BeginDrag(string zoneId, bool resize, MouseButtonEventArgs args)
    {
        if (!_ready)
        {
            return;
        }

        var zone = _workspace.GetZone(zoneId);
        ZoneList.SelectedItem = ((IEnumerable<ZoneRow>)ZoneList.ItemsSource).First(row => row.Zone.Id == zoneId);
        args.Handled = true;
        if (zone.IsLocked)
        {
            SetStatus("区域已锁定，请先在右侧解除锁定并更新设置。");
            return;
        }

        _dragOriginal = zone;
        _dragBefore = _workspace.Zones.ToArray();
        _dragStart = args.GetPosition(PreviewCanvas);
        _dragResize = resize;
        if (!PreviewCanvas.CaptureMouse())
        {
            _dragOriginal = null;
            _dragBefore = null;
        }
    }

    private void PreviewCanvas_MouseMove(object sender, MouseEventArgs e)
    {
        if (_dragOriginal is null || SelectedMonitor is not { } monitor || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var point = e.GetPosition(PreviewCanvas);
        UpdateDrag((point.X - _dragStart.X) / monitor.Bounds.Width, (point.Y - _dragStart.Y) / monitor.Bounds.Height);
    }

    private void UpdateDrag(double dx, double dy)
    {
        if (_dragOriginal is not { } original)
        {
            return;
        }

        var bounds = original.Bounds;
        var updated = _dragResize
            ? new NormalizedRect(bounds.X, bounds.Y,
                Math.Clamp(bounds.Width + dx, Math.Min(0.06, 1 - bounds.X), 1 - bounds.X),
                Math.Clamp(bounds.Height + dy, Math.Min(0.06, 1 - bounds.Y), 1 - bounds.Y))
            : new NormalizedRect(Math.Clamp(bounds.X + dx, 0, Math.Max(0, 1 - bounds.Width)),
                Math.Clamp(bounds.Y + dy, 0, Math.Max(0, 1 - bounds.Height)), bounds.Width, bounds.Height);
        updated = new NormalizedRect(Math.Round(updated.X, 6), Math.Round(updated.Y, 6),
            Math.Round(updated.Width, 6), Math.Round(updated.Height, 6));
        ReplaceZone(original.MoveTo(updated));
        RefreshPlan();
    }

    private void PreviewCanvas_MouseLeftButtonUp(object sender, MouseButtonEventArgs e) => FinishDrag();

    private void FinishDrag()
    {
        if (_dragOriginal is not { } original || _dragBefore is not { } before)
        {
            return;
        }

        var changed = _workspace.GetZone(original.Id).Bounds != original.Bounds;
        _dragOriginal = null;
        _dragBefore = null;
        PreviewCanvas.ReleaseMouseCapture();
        if (changed)
        {
            _undo.Push(before);
            _dirty = true;
        }

        RefreshAll(original.Id);
        SetStatus("区域预览已更新。点击“应用到桌面”更新实际图标位置。");
    }

    private void PreviewCanvas_LostMouseCapture(object sender, MouseEventArgs e) => CancelDrag();

    private void CancelDrag()
    {
        if (_dragBefore is not { } before)
        {
            return;
        }

        var id = _dragOriginal?.Id;
        _dragOriginal = null;
        _dragBefore = null;
        _workspace = new DesktopZoneWorkspace(before);
        PreviewCanvas.ReleaseMouseCapture();
        RefreshAll(id);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _dragOriginal is not null)
        {
            CancelDrag();
            e.Handled = true;
            SetStatus("已取消本次拖动。");
        }

        base.OnPreviewKeyDown(e);
    }
}
