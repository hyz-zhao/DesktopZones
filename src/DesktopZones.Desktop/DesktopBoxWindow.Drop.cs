using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using DesktopZones.Core.Zones;

namespace DesktopZones.Desktop;

public partial class DesktopBoxWindow
{
    private static readonly Brush FooterNormal = FrozenBrush(0x9E, 0xB6, 0xD0);
    private static readonly Brush FooterSuccess = FrozenBrush(0x8C, 0xE8, 0xD0);
    private static readonly Brush FooterError = FrozenBrush(0xFF, 0xBC, 0xA6);
    private DispatcherTimer? _feedbackTimer;
    private (string Label, string Detail, bool Error)? _feedback;
    private bool _fileDragOver;

    public event EventHandler<DesktopBoxFilesDroppedEventArgs>? FilesDropped;

    private void Box_PreviewDragOver(object sender, DragEventArgs e)
    {
        e.Effects = FilesDropped is not null && !IsManipulating
            ? GetFileDropEffect(e.Data, e.AllowedEffects) : DragDropEffects.None;
        SetDropHint(e.Effects != DragDropEffects.None);
        e.Handled = true;
    }

    private void Box_PreviewDragLeave(object sender, DragEventArgs e) => SetDropHint(false);

    private void Box_PreviewDrop(object sender, DragEventArgs e)
    {
        SetDropHint(false);
        e.Handled = true;
        e.Effects = DragDropEffects.None;
        var handler = FilesDropped;
        if (handler is null || IsManipulating) return;

        var effect = GetFileDropEffect(e.Data, e.AllowedEffects);
        if (effect == DragDropEffects.None) return;

        string[]? paths;
        try
        {
            paths = e.Data.GetData(DataFormats.FileDrop, autoConvert: false) as string[];
        }
        catch (ExternalException)
        {
            paths = null;
        }

        if (paths is not { Length: > 0 })
        {
            ShowFeedback("未读到文件路径", "请直接拖入桌面上的文件、文件夹或快捷方式。", error: true);
            return;
        }

        var request = new DesktopBoxFilesDroppedEventArgs(Definition.Zone.Id, paths);
        handler(this, request);
        if (request.Accepted) e.Effects = effect;
    }

    internal static DragDropEffects GetFileDropEffect(IDataObject data, DragDropEffects allowed)
    {
        // 不返回 Move，也不读取虚拟系统项或要求拖放源删除原件。
        var effect = (allowed & DragDropEffects.Link) != 0 ? DragDropEffects.Link : allowed & DragDropEffects.Copy;
        if (effect == DragDropEffects.None) return effect;
        try
        {
            return data.GetDataPresent(DataFormats.FileDrop, autoConvert: false) ? effect : DragDropEffects.None;
        }
        catch (ExternalException)
        {
            return DragDropEffects.None;
        }
    }

    internal void ShowFeedback(string label, string detail, bool error)
    {
        _feedback = (label, detail, error);
        if (_feedbackTimer is null)
        {
            _feedbackTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
            _feedbackTimer.Tick += (_, _) =>
            {
                _feedbackTimer.Stop();
                _feedback = null;
                UpdateFooter();
            };
        }
        _feedbackTimer.Stop();
        _feedbackTimer.Start();
        UpdateFooter();
    }

    private void SetDropHint(bool active)
    {
        if (_fileDragOver == active) return;
        _fileDragOver = active;
        UpdateFooter();
    }

    private void UpdateFooter()
    {
        var canReorder = Definition.Zone.Layout.SortMode == DesktopZoneSortMode.Manual;
        var transferTarget = _dragSource is not null && _dragSource != this;
        var sorting = _dragSource == this;
        DropOutline.Visibility = _fileDragOver || transferTarget ? Visibility.Visible : Visibility.Collapsed;
        var defaultLabel = Placement.IsTemporary ? "原显示器离线 · 临时显示" : ItemCount == 0 ? "拖入桌面图标"
            : canReorder ? "拖动排序或跨框移动" : "自动排序 · 可拖到其他框";
        FooterText.Text = _fileDragOver ? "松开添加入口 · 原图标保留"
            : transferTarget ? "松开移入此框 · 不移动文件"
            : sorting ? canReorder ? "松开调整顺序 · Esc 取消" : "当前为自动排序 · 可拖到另一框"
            : _itemDrag is not null ? "拖到其他框 · Esc 取消" : _feedback?.Label ?? defaultLabel;
        FooterText.ToolTip = _fileDragOver ? "只保存归属，不移动文件"
            : sorting && !canReorder ? ManualOrderHint
            : _feedback?.Detail ?? (Placement.IsTemporary
                ? "原显示器重新连接后回到保存位置；可整理图标，但不能拖动或缩放这个临时框。"
                : "在收纳框的图标区松开；拖到所有框之外后松手可取消。");
        FooterText.Foreground = _fileDragOver || _itemDrag is not null || transferTarget ? FooterSuccess : _feedback is { Error: true } ? FooterError
            : _feedback is not null ? FooterSuccess : FooterNormal;
    }

    private static Brush FrozenBrush(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}
