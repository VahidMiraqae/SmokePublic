using System;
using System.Globalization;
using System.Windows.Data;

namespace MyHoster.Views
{
    /// <summary>Displays an em dash for null/empty/whitespace string values.</summary>
    public class NullOrEmptyToDashConverter : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
            => value is string s && !string.IsNullOrWhiteSpace(s) ? s : "—";

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }
}
