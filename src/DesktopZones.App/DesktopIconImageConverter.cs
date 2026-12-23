using System.Globalization;
using System.Windows.Data;
using DesktopZones.Core.Desktop;
using DesktopZones.Desktop;

namespace DesktopZones.App;

public sealed class DesktopIconImageConverter : IValueConverter
{
    private readonly DesktopFileIconProvider _icons = new();

    public object? Convert(object value, Type targetType, object parameter, CultureInfo culture) => _icons.Get(value as DesktopIcon);

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
