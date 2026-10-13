using System;
using System.Globalization;
using System.Windows.Data;

namespace AShort.Hoster.Views
{
    public class NullOrEmptyToDashConverter : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
            => value is string s && !string.IsNullOrWhiteSpace(s) ? s : "\u2014";

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }
}
