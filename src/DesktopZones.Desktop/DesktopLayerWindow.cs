using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using DesktopZones.Core.Geometry;
using DesktopZones.Desktop.Interop;

namespace DesktopZones.Desktop;

/// <summary>
/// 桌面分区浮层。默认兼容模式位于桌面宿主上方，完全鼠标穿透、非置顶、不激活。
/// </summary>
public sealed class DesktopLayerWindow : Window
{
    private readonly Canvas _canvas;
    private DesktopLayerAttachmentPlan? _attachmentPlan;
    private IntPtr _windowHandle;
    private bool _isInteractive;

    public DesktopLayerWindow(DesktopMonitorInfo monitor)
    {
        ArgumentNullException.ThrowIfNull(monitor);
        Monitor = monitor;

        var localDipBounds = DesktopLayerGeometry.ToDipRect(
            new PixelRect(0, 0, monitor.Bounds.Width, monitor.Bounds.Height),
            monitor.DpiScaleX,
            monitor.DpiScaleY);

        _canvas = new Canvas
        {
            Width = localDipBounds.Width,
            Height = localDipBounds.Height,
            ClipToBounds = true,
            IsHitTestVisible = false,
            UseLayoutRounding = true,
            SnapsToDevicePixels = true,
        };

        Title = $"DesktopZones Layer - {monitor.DeviceName}";
        Width = localDipBounds.Width;
        Height = localDipBounds.Height;
        Left = 0;
        Top = 0;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = false;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        ShowActivated = false;
        Focusable = false;
        SizeToContent = SizeToContent.Manual;
        Content = _canvas;
    }

    public DesktopMonitorInfo Monitor { get; }

    public IReadOnlyList<DesktopZoneVisual> Zones { get; private set; } = Array.Empty<DesktopZoneVisual>();

    public bool IsInteractive => _isInteractive;

    public DesktopLayerAttachmentPlan? AttachmentPlan => _attachmentPlan;

    public void UpdateZones(IEnumerable<DesktopZoneVisual> zones)
    {
        ArgumentNullException.ThrowIfNull(zones);

        if (!Dispatcher.CheckAccess())
        {
            throw new InvalidOperationException("区域视觉必须在 UI 线程上更新。");
        }

        Zones = zones.ToArray();
        RenderZones();
    }

    public void ShowOnDesktop(
        DesktopLayerAttachmentPlan attachmentPlan,
        bool interactive = false)
    {
        ArgumentNullException.ThrowIfNull(attachmentPlan);

        if (IsVisible)
        {
            Reattach(attachmentPlan, interactive);
            return;
        }

        _attachmentPlan = attachmentPlan;
        Opacity = 0;

        try
        {
            Show();
            _windowHandle = new WindowInteropHelper(this).Handle;

            if (_windowHandle == IntPtr.Zero)
            {
                throw new DesktopLayerException("无法创建桌面浮层窗口句柄。");
            }

            AttachNative(attachmentPlan, interactive);
            RenderZones();
            Opacity = 1;
            // 首次跨入另一 DPI 显示器后，WPF 会异步采用建议尺寸。待它完成后按物理边界校准。
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(RefreshPhysicalBounds));
        }
        catch
        {
            _attachmentPlan = null;
            _isInteractive = false;
            if (IsLoaded)
            {
                Close();
            }

            throw;
        }
    }

    public void Reattach(DesktopLayerAttachmentPlan attachmentPlan)
    {
        ArgumentNullException.ThrowIfNull(attachmentPlan);
        Reattach(attachmentPlan, _isInteractive);
    }

    public void Reattach(DesktopLayerAttachmentPlan attachmentPlan, bool interactive)
    {
        ArgumentNullException.ThrowIfNull(attachmentPlan);

        _attachmentPlan = attachmentPlan;
        if (_windowHandle != IntPtr.Zero)
        {
            AttachNative(attachmentPlan, interactive);
        }
    }

    public void SetInteractive(bool interactive)
    {
        _isInteractive = interactive;
        _canvas.IsHitTestVisible = interactive;

        if (_attachmentPlan is not null && _windowHandle != IntPtr.Zero)
        {
            AttachNative(_attachmentPlan, interactive);
        }
    }

    public DesktopLayerWindowDiagnostics GetDiagnostics()
    {
        if (_windowHandle == IntPtr.Zero)
        {
            return new DesktopLayerWindowDiagnostics(
                IntPtr.Zero,
                IntPtr.Zero,
                0,
                0,
                null,
                false,
                _isInteractive,
                _attachmentPlan?.Mode);
        }

        var windowStyle = TryReadWindowLong(_windowHandle, NativeMethods.GwlStyle);
        var extendedStyle = TryReadWindowLong(_windowHandle, NativeMethods.GwlExStyle);
        var parentHandle = NativeMethods.GetParent(_windowHandle);
        PixelRect? bounds = NativeMethods.GetWindowRect(_windowHandle, out var nativeRect)
            ? nativeRect.ToPixelRect()
            : null;

        return new DesktopLayerWindowDiagnostics(
            _windowHandle,
            parentHandle,
            windowStyle,
            extendedStyle,
            bounds,
            (extendedStyle & NativeMethods.WsExTransparent) != 0,
            _isInteractive,
            _attachmentPlan?.Mode);
    }

    protected override void OnClosed(EventArgs e)
    {
        _windowHandle = IntPtr.Zero;
        base.OnClosed(e);
    }

    private void AttachNative(DesktopLayerAttachmentPlan attachmentPlan, bool interactive)
    {
        try
        {
            AttachNativeCore(attachmentPlan, interactive);
        }
        catch (Win32Exception exception)
        {
            throw new DesktopLayerException("挂载桌面浮层失败。", exception);
        }
    }

    private void AttachNativeCore(DesktopLayerAttachmentPlan attachmentPlan, bool interactive)
    {
        if (!NativeMethods.IsWindow(attachmentPlan.DesktopHost.HostHandle))
        {
            throw new DesktopLayerException("桌面图标宿主窗口已经失效，无法挂载浮层。");
        }

        var useChildAttachment = attachmentPlan.IsChildAttachment && !interactive;
        if (useChildAttachment && !NativeMethods.IsWindow(attachmentPlan.ParentHandle))
        {
            throw new DesktopLayerException("壁纸 WorkerW 窗口已经失效，无法挂载浮层。");
        }

        _isInteractive = interactive;
        _canvas.IsHitTestVisible = interactive;
        Focusable = interactive;

        var extendedStyle = ReadWindowLong(_windowHandle, NativeMethods.GwlExStyle);
        extendedStyle &= ~NativeMethods.WsExAppWindow;
        extendedStyle |= NativeMethods.WsExToolWindow;

        if (interactive)
        {
            extendedStyle &= ~NativeMethods.WsExTransparent;
            extendedStyle &= ~NativeMethods.WsExNoActivate;
        }
        else
        {
            extendedStyle |= NativeMethods.WsExTransparent;
            extendedStyle |= NativeMethods.WsExNoActivate;
            extendedStyle |= NativeMethods.WsExLayered;
        }

        WriteWindowLong(_windowHandle, NativeMethods.GwlExStyle, extendedStyle);

        var windowStyle = ReadWindowLong(_windowHandle, NativeMethods.GwlStyle);
        if (useChildAttachment)
        {
            windowStyle = (windowStyle | NativeMethods.WsChild) & ~NativeMethods.WsPopup;
        }
        else
        {
            windowStyle = (windowStyle | NativeMethods.WsPopup) & ~NativeMethods.WsChild;
        }

        WriteWindowLong(_windowHandle, NativeMethods.GwlStyle, windowStyle);

        if (useChildAttachment)
        {
            SetParentChecked(_windowHandle, attachmentPlan.ParentHandle);

            var parentClientOrigin = GetClientOriginOnScreen(attachmentPlan.ParentHandle);
            var relativeX = Monitor.Bounds.X - parentClientOrigin.X;
            var relativeY = Monitor.Bounds.Y - parentClientOrigin.Y;

            SetWindowPosition(
                _windowHandle,
                new IntPtr(NativeMethods.HwndTop),
                relativeX,
                relativeY,
                Monitor.Bounds.Width,
                Monitor.Bounds.Height);
            return;
        }

        SetParentChecked(_windowHandle, IntPtr.Zero);

        var insertAfter = attachmentPlan.InsertAfterHandle;
        if (interactive || attachmentPlan.Mode == DesktopLayerAttachmentMode.TopLevelAboveDesktopHost)
        {
            insertAfter = GetDesktopInsertAfter(attachmentPlan.DesktopHost.HostHandle);
        }

        if (insertAfter == IntPtr.Zero && !interactive
            && attachmentPlan.Mode != DesktopLayerAttachmentMode.TopLevelAboveDesktopHost)
        {
            insertAfter = attachmentPlan.DesktopHost.HostHandle;
        }

        SetWindowPosition(
            _windowHandle,
            insertAfter,
            Monitor.Bounds.X,
            Monitor.Bounds.Y,
            Monitor.Bounds.Width,
            Monitor.Bounds.Height);
    }

    /// <summary>
    /// Explorer 点击/显示桌面后会改变 Z 序。仅调整本程序浮层，不激活、不置顶、不重建窗口。
    /// </summary>
    internal void RefreshDesktopZOrder(IReadOnlySet<IntPtr> layerHandles)
    {
        RefreshPhysicalBounds();
        if (_windowHandle == IntPtr.Zero || _isInteractive
            || _attachmentPlan?.Mode != DesktopLayerAttachmentMode.TopLevelAboveDesktopHost)
        {
            return;
        }

        var preceding = NativeMethods.GetWindow(_attachmentPlan.DesktopHost.HostHandle, NativeMethods.GwHwndPrev);
        // 多屏浮层作为一组位于桌面上方；不在每次轮询中反复交换窗口顺序。
        var sibling = preceding;
        while (layerHandles.Contains(sibling))
        {
            if (sibling == _windowHandle)
            {
                return;
            }

            sibling = NativeMethods.GetWindow(sibling, NativeMethods.GwHwndPrev);
        }

        if (!NativeMethods.SetWindowPos(_windowHandle, GetDesktopInsertAfter(_attachmentPlan.DesktopHost.HostHandle), 0, 0, 0, 0,
            NativeMethods.SwpNoMove | NativeMethods.SwpNoSize | NativeMethods.SwpNoActivate | NativeMethods.SwpNoOwnerZOrder))
        {
            throw new DesktopLayerException("恢复桌面分区层级失败。", new Win32Exception(Marshal.GetLastPInvokeError()));
        }
    }

    private void RefreshPhysicalBounds()
    {
        if (_windowHandle == IntPtr.Zero || _attachmentPlan is null || !IsLoaded)
        {
            return;
        }

        var dpi = VisualTreeHelper.GetDpi(this);
        Width = Monitor.Bounds.Width / dpi.DpiScaleX;
        Height = Monitor.Bounds.Height / dpi.DpiScaleY;
        _canvas.Width = Width;
        _canvas.Height = Height;

        if (!NativeMethods.GetWindowRect(_windowHandle, out var actual)
            || actual.ToPixelRect() == Monitor.Bounds)
        {
            return;
        }

        var x = Monitor.Bounds.X;
        var y = Monitor.Bounds.Y;
        if (_attachmentPlan.IsChildAttachment && !_isInteractive)
        {
            var origin = GetClientOriginOnScreen(_attachmentPlan.ParentHandle);
            x -= origin.X;
            y -= origin.Y;
        }

        if (!NativeMethods.SetWindowPos(_windowHandle, IntPtr.Zero, x, y,
            Monitor.Bounds.Width, Monitor.Bounds.Height,
            NativeMethods.SwpNoZOrder | NativeMethods.SwpNoActivate | NativeMethods.SwpNoOwnerZOrder))
        {
            throw new DesktopLayerException("校准桌面分区物理尺寸失败。", new Win32Exception(Marshal.GetLastPInvokeError()));
        }
    }

    private static IntPtr GetDesktopInsertAfter(IntPtr desktopHostHandle)
    {
        var preceding = NativeMethods.GetWindow(desktopHostHandle, NativeMethods.GwHwndPrev);
        // 紧邻桌面的是任务栏等置顶窗口时，不能沿用它的 TOPMOST 分组。
        return preceding == IntPtr.Zero
            || (TryReadWindowLong(preceding, NativeMethods.GwlExStyle) & NativeMethods.WsExTopmost) != 0
                ? new IntPtr(NativeMethods.HwndNoTopmost)
                : preceding;
    }

    private void RenderZones()
    {
        _canvas.Children.Clear();

        foreach (var zone in Zones)
        {
            var clippedBounds = DesktopLayerGeometry.ClipToMonitor(zone.Bounds, Monitor.Bounds);
            if (clippedBounds is null)
            {
                continue;
            }

            var localBounds = DesktopLayerGeometry.ToMonitorLocal(
                clippedBounds.Value,
                Monitor.Bounds);
            var dipBounds = DesktopLayerGeometry.ToDipRect(
                localBounds,
                Monitor.DpiScaleX,
                Monitor.DpiScaleY);

            if (dipBounds.Width <= 0 || dipBounds.Height <= 0)
            {
                continue;
            }

            var border = new Border
            {
                Width = dipBounds.Width,
                Height = dipBounds.Height,
                CornerRadius = new CornerRadius(Math.Max(0, zone.CornerRadius)),
                Background = CreateBrush(zone.AccentColor,
                    _attachmentPlan?.Mode == DesktopLayerAttachmentMode.TopLevelAboveDesktopHost
                        ? Math.Min(zone.BackgroundOpacity, 0.08)
                        : zone.BackgroundOpacity),
                BorderBrush = CreateBrush(zone.AccentColor, zone.BorderOpacity),
                BorderThickness = new Thickness(2),
                ClipToBounds = true,
                SnapsToDevicePixels = true,
            };

            if (zone.Bounds.X >= Monitor.Bounds.X && zone.Bounds.Y >= Monitor.Bounds.Y)
            {
                border.Child = new TextBlock
                {
                    Text = zone.Title,
                    Margin = new Thickness(12, 8, 12, 0),
                    Background = new SolidColorBrush(Color.FromArgb(190, 18, 38, 61)),
                    Padding = new Thickness(8, 3, 8, 3),
                    FontSize = 14,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(Color.FromArgb(230, 255, 255, 255)),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Top,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                };
            }

            Canvas.SetLeft(border, dipBounds.X);
            Canvas.SetTop(border, dipBounds.Y);
            _canvas.Children.Add(border);
        }
    }

    private static Brush CreateBrush(Color color, double opacity)
    {
        var clampedOpacity = Math.Clamp(opacity, 0.0, 1.0);
        var alpha = (byte)Math.Round(255 * clampedOpacity);
        var brush = new SolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B));
        brush.Freeze();
        return brush;
    }

    private static PixelPoint GetClientOriginOnScreen(IntPtr windowHandle)
    {
        var point = new NativePoint();
        if (!NativeMethods.ClientToScreen(windowHandle, ref point))
        {
            throw new Win32Exception(
                Marshal.GetLastPInvokeError(),
                "转换壁纸 WorkerW 客户区坐标失败。");
        }

        return new PixelPoint(point.X, point.Y);
    }

    private static int ReadWindowLong(IntPtr windowHandle, int index)
    {
        Marshal.SetLastPInvokeError(0);
        var value = NativeMethods.GetWindowLong(windowHandle, index);
        var error = Marshal.GetLastPInvokeError();
        if (value == 0 && error != 0)
        {
            throw new Win32Exception(error, "读取浮层窗口样式失败。");
        }

        return value;
    }

    private static int TryReadWindowLong(IntPtr windowHandle, int index)
    {
        Marshal.SetLastPInvokeError(0);
        var value = NativeMethods.GetWindowLong(windowHandle, index);
        return value == 0 && Marshal.GetLastPInvokeError() != 0 ? 0 : value;
    }

    private static void WriteWindowLong(IntPtr windowHandle, int index, int value)
    {
        Marshal.SetLastPInvokeError(0);
        NativeMethods.SetWindowLong(windowHandle, index, value);
        var error = Marshal.GetLastPInvokeError();
        if (error != 0)
        {
            throw new Win32Exception(error, "设置浮层窗口样式失败。");
        }
    }

    private static void SetParentChecked(IntPtr windowHandle, IntPtr newParentHandle)
    {
        Marshal.SetLastPInvokeError(0);
        var previousParent = NativeMethods.SetParent(windowHandle, newParentHandle);
        var error = Marshal.GetLastPInvokeError();
        if (previousParent == IntPtr.Zero && error != 0)
        {
            throw new Win32Exception(error, "设置浮层父窗口失败。");
        }
    }

    private static void SetWindowPosition(
        IntPtr windowHandle,
        IntPtr insertAfter,
        int x,
        int y,
        int width,
        int height)
    {
        const uint flags = NativeMethods.SwpNoActivate | NativeMethods.SwpFrameChanged | NativeMethods.SwpNoOwnerZOrder;

        if (!NativeMethods.SetWindowPos(
                windowHandle,
                insertAfter,
                x,
                y,
                width,
                height,
                flags))
        {
            throw new Win32Exception(
                Marshal.GetLastPInvokeError(),
                "设置浮层窗口位置失败。");
        }
    }
}
