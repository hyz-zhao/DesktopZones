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
    private DesktopBoxWindow? _dragSource;
    private DispatcherTimer? _itemScrollTimer;

    public event EventHandler<DesktopBoxItemPlacementEventArgs>? ItemPlacementRequested;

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
            if (ItemPlacementRequested is null || IsManipulating || _fileDragOver) return;
            var index = IconItems.Items.IndexOf(press.Button.DataContext);
            if (index < 0 || !ItemsSurface.CaptureMouse()) return;
            _itemDrag = new ItemDrag(index, Definition.Items[index].Identity);
            UpdateFooter();
        }

        UpdateItemDragPreview();
        e.Handled = true;
    }

    private void Window_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        _itemPress = null;
        if (_itemDrag is not { } drag) return;

        e.Handled = true;
        var preview = LocateDrop(drag);
        CancelItemDrag();
        if (preview is null) return;
        var target = preview.Window;
        if (target == this && preview.Placement is null)
        {
            if (Definition.Zone.Layout.SortMode != DesktopZoneSortMode.Manual)
                ShowFeedback("请先切换到手动顺序", ManualOrderHint, error: true);
            return;
        }

        var anchor = preview.Placement is { } placement ? target.Definition.Items[placement.AnchorIndex].Identity : null;
        ItemPlacementRequested?.Invoke(this, new DesktopBoxItemPlacementEventArgs(Definition.Zone.Id, target.Definition.Zone.Id,
            drag.Identity, anchor, preview.Placement?.InsertAfter == true));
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

    private DropPreview? LocateDrop(ItemDrag drag)
    {
        // 用屏幕物理坐标命中真正可见的本程序窗口，再换算到该窗口自己的 DPI；不向 Explorer 投递拖放。
        if (!GetCursorPos(out var cursor) || _findBoxUnderPointer(cursor) is not { } window) return null;
        var point = window.ItemsSurface.PointFromScreen(new Point(cursor.X, cursor.Y));
        if (!window.TryGetIconViewport(point, out var viewport)) return null;

        Rect[]? cells = null;
        DesktopBoxInsertionTarget? placement = null;
        if (window.Definition.Zone.Layout.SortMode == DesktopZoneSortMode.Manual && window.ItemCount > 0)
        {
            cells = (drag.Preview?.Window == window ? drag.Preview.Cells : null) ?? window.MeasureReorderCells();
            if (cells is null) return null;
            placement = DesktopBoxInsertionGeometry.FindTarget(cells, window.ItemsSurface.TranslatePoint(point, window.IconItems));
            if (window == this && placement is { } slot && (slot.SlotIndex == drag.SourceIndex || slot.SlotIndex == drag.SourceIndex + 1))
                placement = null;
        }
        return new DropPreview(window, point, viewport, cells, placement);
    }

    private void UpdateItemDragPreview()
    {
        if (_itemDrag is not { } drag) return;
        var preview = LocateDrop(drag);
        SetDropPreview(drag, preview);

        if (preview is not null && preview.Window.GetEdgeScrollOffset(preview.Point, preview.Viewport) != preview.Window.Scroller.VerticalOffset)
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

    private void SetDropPreview(ItemDrag drag, DropPreview? preview)
    {
        var previous = drag.Preview?.Window;
        drag.Preview = preview;
        if (previous != preview?.Window)
        {
            if (previous is not null)
            {
                previous._dragSource = null;
                previous.InsertionMark.Visibility = Visibility.Collapsed;
                previous.UpdateFooter();
            }
            if (preview is not null)
            {
                preview.Window._dragSource = this;
                preview.Window.UpdateFooter();
            }
        }

        if (preview is not null) preview.Window.DrawInsertionMark(preview);
    }

    private void DrawInsertionMark(DropPreview preview)
    {
        var viewport = preview.Viewport;
        InsertionMark.Visibility = Visibility.Collapsed;
        if (preview.Placement is not { } placement || preview.Cells is not { } cells || viewport.Width < InsertionMark.Width) return;
        var cell = cells[placement.AnchorIndex];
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

        UpdateItemDragPreview();
        if (_itemDrag?.Preview is { } preview)
            preview.Window.Scroller.ScrollToVerticalOffset(preview.Window.GetEdgeScrollOffset(preview.Point, preview.Viewport));
    }

    private void ItemScroller_ScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        _dragSource?.UpdateItemDragPreview();
    }

    private void ItemsSurface_LostMouseCapture(object sender, MouseEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, ItemsSurface)) CancelItemDrag();
    }

    private void ItemsSurface_SizeChanged(object sender, SizeChangedEventArgs e) => CancelParticipantDrag();

    private void CancelParticipantDrag()
    {
        _dragSource?.CancelItemDrag();
        CancelItemDrag();
    }

    private void CancelItemDrag()
    {
        _itemPress = null;
        if (_itemDrag is not { } drag) return;
        _itemDrag = null;
        _itemScrollTimer?.Stop();
        SetDropPreview(drag, null);
        if (ItemsSurface.IsMouseCaptured) ItemsSurface.ReleaseMouseCapture();
        UpdateFooter();
    }

    private sealed record ItemDrag(int SourceIndex, string Identity)
    {
        public DropPreview? Preview { get; set; }
    }

    private sealed record DropPreview(DesktopBoxWindow Window, Point Point, Rect Viewport, Rect[]? Cells, DesktopBoxInsertionTarget? Placement);
}
