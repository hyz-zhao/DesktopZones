using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using DesktopZones.Core.Geometry;
using DesktopZones.Core.Zones;
using DesktopZones.Desktop.Interop;

namespace DesktopZones.Desktop;

/// <summary>每个收纳框只有自己的交互窗口，框外不拦截鼠标。内容由 ScrollViewer 裁剪。</summary>
public partial class DesktopBoxWindow : Window
{
    private readonly DesktopFileIconProvider _iconProvider;
    private readonly Func<NativePoint, DesktopBoxWindow?> _findBoxUnderPointer;
    private IntPtr _handle;
    private PixelRect _bounds;
    private PixelRect _gestureBounds;
    private NativePoint _gestureCursor;
    private Thumb? _gestureThumb;
    private bool _resizeGesture;
    private IReadOnlyList<DesktopBoxEntry>? _entries;

    internal DesktopBoxPlacement Placement { get; private set; }
    public DesktopBoxDefinition Definition => Placement.Definition;
    public PixelRect PhysicalBounds => _bounds;
    public PixelRect? ActualPhysicalBounds => _handle != IntPtr.Zero && NativeMethods.GetWindowRect(_handle, out var rect)
        ? rect.ToPixelRect() : null;
    public IntPtr WindowHandle => _handle;
    public int ItemCount => IconItems.Items.Count;
    public double ScrollableHeight => Scroller.ScrollableHeight;
    public double VerticalOffset => Scroller.VerticalOffset;
    public bool IsManipulating => _gestureThumb is not null || _itemDrag is not null;
    internal bool HasInteraction => IsManipulating || _itemPress?.Button.IsMouseCaptured == true || _fileDragOver;
    internal bool IsServiceClosing { get; set; }
    public event EventHandler<DesktopBoxBoundsChangedEventArgs>? BoundsCommitted;
    public event Action<string, DesktopBoxEntry>? ItemInvoked;
    public event Action<string, DesktopBoxEntry>? ItemLocationRequested;
    public event Action<string, DesktopBoxEntry>? ItemRemovalRequested;
    public event Action<string>? ManageRequested;

    internal DesktopBoxWindow(DesktopBoxPlacement placement, DesktopFileIconProvider iconProvider, Func<NativePoint, DesktopBoxWindow?> findBoxUnderPointer)
    {
        _iconProvider = iconProvider;
        _findBoxUnderPointer = findBoxUnderPointer;
        Placement = placement;
        InitializeComponent();
        SizeChanged += (_, _) => TitleText.MaxWidth = Math.Max(45, ActualWidth - 115);
        IsVisibleChanged += (_, _) => { if (!IsVisible) CancelDesktopInteraction(); };
        UpdatePlacement(placement);
    }

    internal void UpdatePlacement(DesktopBoxPlacement placement)
    {
        var definition = placement.Definition;
        var itemsChanged = _entries is null || !_entries.SequenceEqual(definition.Items);
        if (Placement.Monitor != placement.Monitor || Placement.Bounds != placement.Bounds
            || Placement.IsTemporary != placement.IsTemporary || Definition.Zone.IsLocked != definition.Zone.IsLocked)
        {
            CancelDesktopInteraction();
        }
        else if (itemsChanged || Definition.Zone.Layout.SortMode != definition.Zone.Layout.SortMode)
        {
            CancelParticipantDrag();
        }

        Placement = placement;
        var zone = definition.Zone;
        Title = $"DesktopZones Box - {zone.Title}";
        TitleText.Text = zone.Title + (placement.IsTemporary ? " · 临时" : zone.IsLocked ? " · 锁定" : "");
        CountText.Text = $"{definition.Items.Count} 项";
        MoveThumb.IsEnabled = !zone.IsLocked && !placement.IsTemporary;
        ResizeThumb.Visibility = MoveThumb.IsEnabled ? Visibility.Visible : Visibility.Hidden;
        var argb = zone.Style.AccentColorArgb;
        Frame.BorderBrush = new SolidColorBrush(Color.FromArgb(185, (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));
        if (itemsChanged)
        {
            var offset = Scroller.VerticalOffset;
            _entries = definition.Items.ToArray();
            IconItems.ItemsSource = _entries.Select(entry => new BoxItemView(entry, _iconProvider.Get(entry.Icon))).ToArray();
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => Scroller.ScrollToVerticalOffset(offset)));
        }

        EmptyText.Visibility = definition.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateFooter();
        if (!IsManipulating) SetPhysicalBounds(placement.Bounds);
    }

    internal void SuspendOnDesktop()
    {
        CancelDesktopInteraction();
        if (IsVisible) Hide();
    }

    internal void CancelDesktopInteraction()
    {
        CancelParticipantDrag();
        SetDropHint(false);
        if (_gestureThumb is not { } thumb) return;
        _gestureThumb = null;
        thumb.CancelDrag();
        _bounds = Placement.Bounds;
    }

    internal void ShowOnDesktop()
    {
        if (!IsVisible)
        {
            Opacity = 0;
            Show();
            _handle = new WindowInteropHelper(this).Handle;
            var style = NativeMethods.GetWindowLong(_handle, NativeMethods.GwlExStyle);
            style = (style | NativeMethods.WsExToolWindow) & ~NativeMethods.WsExAppWindow;
            // 只有收纳框内需要接收输入，不能沿用背景浮层的全穿透样式。
            style &= ~NativeMethods.WsExTransparent;
            NativeMethods.SetWindowLong(_handle, NativeMethods.GwlExStyle, style);
            CorrectPhysicalBounds();
            Opacity = 1;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(CorrectPhysicalBounds));
        }
    }

    internal void MaintainDesktopOrder(IntPtr desktopHost, IReadOnlySet<IntPtr> boxHandles)
    {
        CorrectPhysicalBounds();
        if (_handle == IntPtr.Zero || IsActive || IsManipulating || _dragSource is not null) return;
        var preceding = NativeMethods.GetWindow(desktopHost, NativeMethods.GwHwndPrev);
        var sibling = preceding;
        while (boxHandles.Contains(sibling))
        {
            if (sibling == _handle) return;
            sibling = NativeMethods.GetWindow(sibling, NativeMethods.GwHwndPrev);
        }

        if (preceding == IntPtr.Zero || (NativeMethods.GetWindowLong(preceding, NativeMethods.GwlExStyle) & NativeMethods.WsExTopmost) != 0)
        {
            preceding = new IntPtr(NativeMethods.HwndNoTopmost);
        }

        if (!NativeMethods.SetWindowPos(_handle, preceding, 0, 0, 0, 0,
            NativeMethods.SwpNoSize | NativeMethods.SwpNoMove | NativeMethods.SwpNoActivate | NativeMethods.SwpNoOwnerZOrder))
        {
            throw new DesktopLayerException("调整桌面收纳框层级失败。", new Win32Exception(Marshal.GetLastPInvokeError()));
        }
    }

    private void SetPhysicalBounds(PixelRect bounds)
    {
        _bounds = bounds;
        if (_handle == IntPtr.Zero)
        {
            Width = bounds.Width / Placement.Monitor.DpiScaleX;
            Height = bounds.Height / Placement.Monitor.DpiScaleY;
        }
        else CorrectPhysicalBounds();
    }

    private void CorrectPhysicalBounds()
    {
        if (_handle == IntPtr.Zero) return;
        var dpi = VisualTreeHelper.GetDpi(this);
        Width = _bounds.Width / dpi.DpiScaleX;
        Height = _bounds.Height / dpi.DpiScaleY;
        if (NativeMethods.GetWindowRect(_handle, out var rect) && rect.ToPixelRect() == _bounds) return;
        if (!NativeMethods.SetWindowPos(_handle, IntPtr.Zero, _bounds.X, _bounds.Y, _bounds.Width, _bounds.Height,
            NativeMethods.SwpNoZOrder | NativeMethods.SwpNoActivate | NativeMethods.SwpNoOwnerZOrder))
        {
            throw new DesktopLayerException("更新桌面收纳框尺寸失败。", new Win32Exception(Marshal.GetLastPInvokeError()));
        }
    }

    private void Move_DragStarted(object sender, DragStartedEventArgs e) => BeginGesture((Thumb)sender, false);
    private void Resize_DragStarted(object sender, DragStartedEventArgs e) => BeginGesture((Thumb)sender, true);

    private void BeginGesture(Thumb thumb, bool resize)
    {
        if (Definition.Zone.IsLocked || Placement.IsTemporary || !GetCursorPos(out _gestureCursor))
        {
            thumb.CancelDrag();
            return;
        }

        _gestureThumb = thumb;
        _resizeGesture = resize;
        _gestureBounds = _bounds;
    }

    private void Gesture_DragDelta(object sender, DragDeltaEventArgs e)
    {
        if (_gestureThumb is null || !GetCursorPos(out var cursor)) return;
        var dx = cursor.X - _gestureCursor.X;
        var dy = cursor.Y - _gestureCursor.Y;
        var candidate = _resizeGesture
            ? _gestureBounds with { Width = _gestureBounds.Width + dx, Height = _gestureBounds.Height + dy }
            : _gestureBounds with { X = _gestureBounds.X + dx, Y = _gestureBounds.Y + dy };
        SetPhysicalBounds(DesktopBoxGeometry.ClampToWorkArea(candidate, Placement.Monitor));
    }

    private void Gesture_DragCompleted(object sender, DragCompletedEventArgs e)
    {
        if (_gestureThumb is null) return;
        _gestureThumb = null;
        if (e.Canceled) SetPhysicalBounds(_gestureBounds);
        else if (_bounds != _gestureBounds)
        {
            BoundsCommitted?.Invoke(this, new DesktopBoxBoundsChangedEventArgs(Definition.Zone.Id, Placement.Monitor.DeviceName,
                DesktopBoxGeometry.ToNormalized(_bounds, Placement.Monitor)));
        }
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        if (_itemDrag is not null || _itemPress is not null)
        {
            CancelItemDrag();
            e.Handled = true;
        }
        else if (_gestureThumb is not null)
        {
            _gestureThumb.CancelDrag();
            e.Handled = true;
        }
    }

    private void Manage_Click(object sender, RoutedEventArgs e) => ManageRequested?.Invoke(Definition.Zone.Id);

    private void Item_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left && ((Button)sender).DataContext is BoxItemView item)
        {
            InvokeItem(item.Entry);
            e.Handled = true;
        }
    }

    private void Item_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && ((Button)sender).DataContext is BoxItemView item)
        {
            InvokeItem(item.Entry);
            e.Handled = true;
        }
    }

    internal void InvokeItem(DesktopBoxEntry entry)
    {
        if (entry.CanOpen) ItemInvoked?.Invoke(Definition.Zone.Id, entry);
    }

    private void Item_Open_Click(object sender, RoutedEventArgs e)
    {
        if (((MenuItem)sender).DataContext is BoxItemView item) InvokeItem(item.Entry);
    }

    private void Item_Locate_Click(object sender, RoutedEventArgs e)
    {
        if (((MenuItem)sender).DataContext is BoxItemView { CanLocate: true } item)
            ItemLocationRequested?.Invoke(Definition.Zone.Id, item.Entry);
    }

    private void Item_Remove_Click(object sender, RoutedEventArgs e)
    {
        if (((MenuItem)sender).DataContext is BoxItemView item) ItemRemovalRequested?.Invoke(Definition.Zone.Id, item.Entry);
    }

    public void ScrollToEnd() => Scroller.ScrollToEnd();

    protected override void OnDeactivated(EventArgs e)
    {
        CancelItemDrag();
        base.OnDeactivated(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        CancelDesktopInteraction();
        _feedbackTimer?.Stop();
        _handle = IntPtr.Zero;
        base.OnClosed(e);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!IsServiceClosing)
        {
            e.Cancel = true;
            ManageRequested?.Invoke(Definition.Zone.Id);
        }
        base.OnClosing(e);
    }

    private sealed record BoxItemView(DesktopBoxEntry Entry, ImageSource? Image)
    {
        public string Name => Entry.DisplayName;
        public bool CanOpen => Entry.CanOpen;
        public bool CanLocate => Entry.LocationPath is not null;
        public string Fallback => Image is not null ? "" : Entry.Problem is not null ? "?"
            : Entry.Icon?.Kind == Core.Desktop.DesktopIconKind.Folder ? "📁" : "▣";
        public string ToolTip => Entry.Problem ?? Entry.Icon?.FileSystemPath ?? Entry.Icon?.ParsingName ?? Entry.DisplayName;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out NativePoint point);
}
