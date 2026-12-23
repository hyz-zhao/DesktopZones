using System.Windows;

namespace DesktopZones.Desktop.Tests;

public sealed class DesktopBoxFileDropTests
{
    [Theory]
    [InlineData(DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link, DragDropEffects.Link)]
    [InlineData(DragDropEffects.Copy | DragDropEffects.Move, DragDropEffects.Copy)]
    [InlineData(DragDropEffects.Move, DragDropEffects.None)]
    [InlineData(DragDropEffects.None, DragDropEffects.None)]
    public void GetFileDropEffect_OnlyOffersLinkOrCopy(DragDropEffects allowed, DragDropEffects expected)
    {
        var fileDrop = new DataObject(DataFormats.FileDrop, new[] { @"C:\Users\Demo\Desktop\资料" });

        Assert.Equal(expected, DesktopBoxWindow.GetFileDropEffect(fileDrop, allowed));
    }

    [Fact]
    public void GetFileDropEffect_RejectsTextAndVirtualItems()
    {
        var text = new DataObject(DataFormats.UnicodeText, @"C:\Users\Demo\Desktop\资料");
        var shellItems = new DataObject("Shell IDList Array", new byte[16]);

        Assert.Equal(DragDropEffects.None, DesktopBoxWindow.GetFileDropEffect(text, DragDropEffects.All));
        Assert.Equal(DragDropEffects.None, DesktopBoxWindow.GetFileDropEffect(shellItems, DragDropEffects.All));
    }
}
