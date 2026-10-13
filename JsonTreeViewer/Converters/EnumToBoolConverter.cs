using System;
using System.Globalization;
using System.Windows.Data;

namespace JsonTreeViewer.Converters;

/// <summary>
/// Two-way binds a RadioButton to an enum value: IsChecked is true when the bound
/// enum equals the ConverterParameter.
/// </summary>
public sealed class EnumToBoolConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value is not null && parameter is not null && value.Equals(parameter);
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        // Only the newly checked radio button writes back; unchecking is ignored.
        if (value is true && parameter is not null)
        {
            return parameter;
        }

        return Binding.DoNothing;
    }
}
