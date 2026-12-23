using DesktopZones.Core.Desktop;
using DesktopZones.Core.Zones;

namespace DesktopZones.Core.Tests.Zones;

public sealed class DesktopBoxDropResolverTests
{
    [Fact]
    public void Resolve_MatchesFolderAndShortcutPathsInDropOrderWithoutDuplicates()
    {
        var shortcut = Icon(0, @"C:\Users\Public\Desktop\工具.lnk", DesktopIconKind.Shortcut);
        var folder = Icon(1, @"C:\Users\Demo\Desktop\项目", DesktopIconKind.Folder);

        var result = DesktopBoxDropResolver.Resolve(
            [@"c:\users\demo\desktop\项目", shortcut.FileSystemPath!, folder.FileSystemPath!], [shortcut, folder]);

        Assert.Equal([DesktopIconIdentityResolver.Resolve(folder), DesktopIconIdentityResolver.Resolve(shortcut)], result.Identities);
        Assert.Equal(0, result.RejectedCount);
    }

    [Fact]
    public void Resolve_DoesNotMatchByDisplayNameOrTreatShortcutTargetAsDesktopEntry()
    {
        var shortcut = Icon(0, @"C:\Users\Demo\Desktop\Tool.lnk", DesktopIconKind.Shortcut) with
        {
            ParsingName = @"C:\Apps\Tool.exe",
        };

        var result = DesktopBoxDropResolver.Resolve(
            [@"C:\Downloads\Tool.lnk", shortcut.ParsingName!, "Tool.lnk", " "], [shortcut]);

        Assert.Empty(result.Identities);
        Assert.Equal(4, result.RejectedCount);
    }

    [Fact]
    public void Resolve_OnlyAcceptsUnambiguousFileSystemEntries()
    {
        var duplicate = Icon(0, @"C:\Users\Demo\Desktop\Duplicate", DesktopIconKind.Folder);
        var other = Icon(2, @"C:\Users\Public\Desktop\Duplicate", DesktopIconKind.Folder);
        var virtualItem = other with { FileSystemPath = null, ParsingName = @"C:\Downloads\Duplicate" };

        var result = DesktopBoxDropResolver.Resolve(
            [duplicate.FileSystemPath!, other.FileSystemPath!, virtualItem.ParsingName!],
            [duplicate, duplicate with { Index = 1 }, other, virtualItem]);

        Assert.Equal([DesktopIconIdentityResolver.Resolve(other)], result.Identities);
        Assert.Equal(2, result.RejectedCount);
    }

    private static DesktopIcon Icon(int index, string path, DesktopIconKind kind) =>
        new(index, Path.GetFileNameWithoutExtension(path), path, path, null, kind, default);
}
