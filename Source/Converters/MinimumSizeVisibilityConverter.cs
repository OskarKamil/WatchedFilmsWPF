using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace WatchedFilmsTracker.Source.Converters;

public class MinimumSizeVisibilityConverter : IValueConverter
{
    public double MinimumSize { get; set; }

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value is double size && size >= MinimumSize ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}