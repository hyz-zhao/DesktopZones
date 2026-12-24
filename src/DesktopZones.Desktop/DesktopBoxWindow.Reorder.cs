using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using DesktopZones.Core.Zones;

namespace DesktopZones.Desktop;

public partial class DesktopBoxWindow
{
    private const string ManualOrderHint = "打开管理窗口，在区域设置中选择「手动顺序」，再更新设置。";
    private (Button Button, Point Origin)? _itemPress;
    private ItemDrag? _itemDrag;
    private DispatcherTimer? _itemScrollTimer;

    public event EventHandler<DesktopBoxItemReorderEventArgs>? ItemReorderRequested;

    private void Item_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        // 保留普通的单击焦点及双击打开；超过系统拖动阈值才开始排序。
        _itemPress = e.ClickCount == 1 && !IsManipulating ? ((Button)sender, e.GetPosition(ItemsSurface)) : null;
    }

    private void Window_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            CancelItemDrag();
            return;
        }

        var point = e.GetPosition(ItemsSurface);
        if (_itemDrag is null)
        {
            if (_itemPress is not { } press || !press.Button.IsMouseCaptured) return;
            if (Math.Abs(point.X - press.Origin.X) < SystemParameters.MinimumHorizontalDragDistance
                && Math.Abs(point.Y - press.Origin.Y) < SystemParameters.MinimumVerticalDragDistance) return;

            _itemPress = null;
            if (ItemReorderRequested is null || IsManipulating || _fileDragOver || ItemCount < 2) return;
            if (Definition.Zone.Layout.SortMode != DesktopZoneSortMode.Manual)
            {
                ShowFeedback("请先切换到手动顺序", ManualOrderHint, error: true);
                return;
            }

            var index = IconItems.Items.IndexOf(press.Button.DataContext);
            if (index < 0 || MeasureReorderCells() is not { } cells || !ItemsSurface.CaptureMouse()) return;
            _itemDrag = new ItemDrag(index, cells);
            UpdateFooter();
        }

        UpdateItemDragPreview(point);
        e.Handled = true;
    }

    private void Window_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        _itemPress = null;
        if (_itemDrag is not { } drag) return;

        e.Handled = true;
        var point = e.GetPosition(ItemsSurface);
        var target = TryGetIconViewport(point, out _) ? FindDropTarget(drag, point) : null;
        var definition = Definition;
        CancelItemDrag();
        if (target is { } placement)
        {
            ItemReorderRequested?.Invoke(this, new DesktopBoxItemReorderEventArgs(definition.Zone.Id,
                definition.Items[drag.SourceIndex].Identity, definition.Items[placement.AnchorIndex].Identity, placement.InsertAfter));
        }
    }

    private Rect[]? MeasureReorderCells()
    {
        var bounds = new Rect[ItemCount];
        for (var index = 0; index < bounds.Length; index++)
        {
            if (IconItems.ItemContainerGenerator.ContainerFromIndex(index) is not FrameworkElement cell
                || cell.ActualWidth <= 0 || cell.ActualHeight <= 0) return null;
            bounds[index] = new Rect(cell.TranslatePoint(new Point(), IconItems), cell.RenderSize);
        }
        return bounds;
    }

    private bool TryGetIconViewport(Point point, out Rect viewport)
    {
        if (Scroller.Template?.FindName("PART_ScrollContentPresenter", Scroller) is FrameworkElement content)
        {
            viewport = new Rect(content.TranslatePoint(new Point(), ItemsSurface), content.RenderSize);
            return viewport.Width > 0 && viewport.Height > 0 && viewport.Contains(point);
        }
        viewport = Rect.Empty;
        return false;
    }

    private DesktopBoxInsertionTarget? FindDropTarget(ItemDrag drag, Point point)
    {
        var target = DesktopBoxInsertionGeometry.FindTarget(drag.Cells, ItemsSurface.TranslatePoint(point, IconItems));
        // 原图标左右两侧都代表原来的位置，不产生插入标记或保存操作。
        return target is { } placement && placement.SlotIndex != drag.SourceIndex && placement.SlotIndex != drag.SourceIndex + 1
            ? target : null;
    }

    private void UpdateItemDragPreview(Point point)
    {
        if (_itemDrag is not { } drag) return;
        if (!TryGetIconViewport(point, out var viewport))
        {
            InsertionMark.Visibility = Visibility.Collapsed;
            _itemScrollTimer?.Stop();
            return;
        }

        DrawInsertionMark(drag, point, viewport);
        if (GetEdgeScrollOffset(point, viewport) != Scroller.VerticalOffset)
        {
            if (_itemScrollTimer is null)
            {
                _itemScrollTimer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(45) };
                _itemScrollTimer.Tick += ItemScrollTimer_Tick;
            }
            if (!_itemScrollTimer.IsEnabled) _itemScrollTimer.Start();
        }
        else _itemScrollTimer?.Stop();
    }

    private void DrawInsertionMark(ItemDrag drag, Point point, Rect viewport)
    {
        InsertionMark.Visibility = Visibility.Collapsed;
        if (FindDropTarget(drag, point) is not { } placement || viewport.Width < InsertionMark.Width) return;
        var cell = drag.Cells[placement.AnchorIndex];
        var origin = IconItems.TranslatePoint(cell.TopLeft, ItemsSurface);
        var boundary = origin.X + (placement.InsertAfter ? cell.Width : 0);
        var top = Math.Max(viewport.Top, origin.Y + 5);
        var bottom = Math.Min(viewport.Bottom, origin.Y + cell.Height - 5);
        if (bottom <= top) return;

        Canvas.SetLeft(InsertionMark, Math.Clamp(boundary - InsertionMark.Width / 2, viewport.Left, viewport.Right - InsertionMark.Width));
        Canvas.SetTop(InsertionMark, top);
        InsertionMark.Height = bottom - top;
        InsertionMark.Visibility = Visibility.Visible;
    }

    private double GetEdgeScrollOffset(Point point, Rect viewport) => Math.Clamp(
        Scroller.VerticalOffset + DesktopBoxInsertionGeometry.ScrollDelta(point.Y - viewport.Top, viewport.Height), 0, Scroller.ScrollableHeight);

    private void ItemScrollTimer_Tick(object? sender, EventArgs e)
    {
        if (Mouse.LeftButton != MouseButtonState.Pressed || !ItemsSurface.IsMouseCaptured)
        {
            CancelItemDrag();
            return;
        }

        var point = Mouse.GetPosition(ItemsSurface);
        if (TryGetIconViewport(point, out var viewport)) Scroller.ScrollToVerticalOffset(GetEdgeScrollOffset(point, viewport));
        else UpdateItemDragPreview(point);
    }

    private void ItemScroller_ScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (_itemDrag is not null) UpdateItemDragPreview(Mouse.GetPosition(ItemsSurface));
    }

    private void ItemsSurface_LostMouseCapture(object sender, MouseEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, ItemsSurface)) CancelItemDrag();
    }

    private void ItemsSurface_SizeChanged(object sender, SizeChangedEventArgs e) => CancelItemDrag();

    private void CancelItemDrag()
    {
        _itemPress = null;
        if (_itemDrag is null) return;
        _itemDrag = null;
        _itemScrollTimer?.Stop();
        InsertionMark.Visibility = Visibility.Collapsed;
        if (ItemsSurface.IsMouseCaptured) ItemsSurface.ReleaseMouseCapture();
        UpdateFooter();
    }

    private sealed record ItemDrag(int SourceIndex, Rect[] Cells);
}
