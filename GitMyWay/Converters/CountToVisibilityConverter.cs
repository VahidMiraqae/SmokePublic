using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace GitMyWay.Converters;

/// <summary>Visible when a collection's Count is above zero -- used to hide the pinned-branches
/// section entirely rather than showing an empty box when nothing is pinned.</summary>
public class CountToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is int count && count > 0 ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
