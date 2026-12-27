using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DesktopZones.Core.Geometry;
using DesktopZones.Core.Zones;
using DesktopZones.Desktop;

namespace DesktopZones.App;

public partial class MainWindow
{
    private DesktopZone? _dragOriginal;
    private DesktopZone[]? _dragBefore;
    private Point _dragStart;
    private bool _dragResize;

    private void DrawPreview()
    {
        if (!_ready) return;
        PreviewCanvas.Children.Clear();
        if (SelectedMonitor is not { } monitor) return;
        PreviewCanvas.Width = monitor.Bounds.Width;
        PreviewCanvas.Height = monitor.Bounds.Height;
        var unit = monitor.Bounds.Width / 1100.0;
        var selectedId = SelectedZone?.Id;
        foreach (var placement in DesktopBoxPlacementPlanner.Plan(CreateBoxes(), _monitors).Where(item => item.Monitor == monitor))
        {
            var zone = placement.Definition.Zone;
            var bounds = placement.Bounds;
            var color = AccentColor(zone);
            var entries = placement.Definition.Items;
            var canMove = !placement.IsTemporary && !zone.IsLocked;
            var box = new Border
            {
                Width = Math.Max(1, bounds.Width), Height = Math.Max(1, bounds.Height),
                Background = new SolidColorBrush(Color.FromArgb(235, 20, 35, 56)),
                BorderBrush = new SolidColorBrush(color),
                BorderThickness = new Thickness((zone.Id == selectedId ? 3 : 1.3) * unit),
                CornerRadius = new CornerRadius(12 * unit), ClipToBounds = true,
                Cursor = canMove ? Cursors.SizeAll : Cursors.Arrow,
                ToolTip = placement.IsTemporary ? "原显示器离线；这里只是临时位置，不会保存。"
                    : $"{zone.Title} · {entries.Count} 项 · 桌面小框内可滚动",
            };
            var content = new Canvas { ClipToBounds = true, IsHitTestVisible = false };
            box.Child = content;
            content.Children.Add(new TextBlock
            {
                Text = zone.Title + $" · {entries.Count}" + (placement.IsTemporary ? " [临时]" : zone.IsLocked ? " [锁定]" : ""),
                Foreground = Brushes.White, FontSize = 18 * unit, FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(10 * unit, 5 * unit, 0, 0),
                MaxWidth = Math.Max(1, bounds.Width - 24 * unit), TextTrimming = TextTrimming.CharacterEllipsis,
            });
            var cellWidth = 80 * monitor.DpiScaleX;
            var cellHeight = 88 * monitor.DpiScaleY;
            var columns = Math.Max(1, (int)((bounds.Width - 28 * monitor.DpiScaleX) / cellWidth));
            var rows = Math.Max(0, (int)((bounds.Height - 70 * monitor.DpiScaleY) / cellHeight));
            var visibleCount = Math.Min(entries.Count, columns * rows);
            for (var index = 0; index < visibleCount; index++)
            {
                var entry = entries[index];
                var item = new StackPanel { Width = cellWidth * 0.88 };
                item.Children.Add(new Border
                {
                    Width = 26 * monitor.DpiScaleX, Height = 28 * monitor.DpiScaleY,
                    CornerRadius = new CornerRadius(4),
                    Background = entry.Icon?.Kind == Core.Desktop.DesktopIconKind.Folder
                        ? new SolidColorBrush(Color.FromRgb(235, 189, 102)) : new SolidColorBrush(Color.FromRgb(161, 201, 241)),
                    Margin = new Thickness(0, 0, 0, 5 * monitor.DpiScaleY),
                });
                item.Children.Add(new TextBlock
                {
                    Text = entry.DisplayName, Foreground = Brushes.White, FontSize = 15 * unit,
                    TextTrimming = TextTrimming.CharacterEllipsis, TextAlignment = TextAlignment.Center,
                });
                Canvas.SetLeft(item, 12 * monitor.DpiScaleX + index % columns * cellWidth);
                Canvas.SetTop(item, 40 * monitor.DpiScaleY + index / columns * cellHeight);
                content.Children.Add(item);
            }
            var hint = new TextBlock
            {
                Text = entries.Count > visibleCount ? $"还有 {entries.Count - visibleCount} 项 ↓ 滚动查看" : "双击打开 · 可滚动",
                FontSize = 13 * unit, Foreground = new SolidColorBrush(Color.FromRgb(160, 190, 220)),
            };
            Canvas.SetLeft(hint, 10 * monitor.DpiScaleX);
            Canvas.SetTop(hint, Math.Max(0, bounds.Height - 26 * monitor.DpiScaleY));
            content.Children.Add(hint);
            box.MouseLeftButtonDown += (_, args) => BeginDrag(zone.Id, false, args);
            Canvas.SetLeft(box, bounds.X - monitor.Bounds.X);
            Canvas.SetTop(box, bounds.Y - monitor.Bounds.Y);
            PreviewCanvas.Children.Add(box);
            if (zone.Id == selectedId && canMove)
            {
                var grip = new Border
                {
                    Width = 15 * unit, Height = 15 * unit, Background = new SolidColorBrush(color),
                    Cursor = Cursors.SizeNWSE, ToolTip = "拖动缩放收纳框",
                };
                grip.MouseLeftButtonDown += (_, args) => BeginDrag(zone.Id, true, args);
                Canvas.SetLeft(grip, bounds.Right - monitor.Bounds.X - 15 * unit);
                Canvas.SetTop(grip, bounds.Bottom - monitor.Bounds.Y - 15 * unit);
                PreviewCanvas.Children.Add(grip);
            }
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
        if (!SameDisplay(SelectedMonitor?.DeviceName, zone.MonitorId))
        {
            SetStatus("原显示器离线；临时框的位置不会写入配置。");
            return;
        }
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
        updated = DesktopBoxGeometry.ToNormalized(DesktopBoxGeometry.ClampToWorkArea(updated.ToPixelRect(SelectedMonitor!.Bounds), SelectedMonitor), SelectedMonitor);
        ReplaceZone(original.MoveTo(updated));
        RefreshPlan();
    }

    private void PreviewCanvas_MouseLeftButtonUp(object sender, MouseButtonEventArgs e) => FinishDrag();

    private void FinishDrag()
    {
        _boxes?.RefreshEnvironment();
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
            _undo.Push(new UndoEntry(before, AutoSaved: false));
            _dirty = true;
        }

        RefreshAll(original.Id);
        SetStatus("收纳框位置和尺寸已更新；更多内容在桌面框内滚动浏览。");
    }

    private void PreviewCanvas_LostMouseCapture(object sender, MouseEventArgs e) => CancelDrag();

    private void CancelDrag(bool refresh = true)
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
        if (refresh) RefreshAll(id);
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
