using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace EnteAdmin.App;

/// <summary>Visible cuando hay valor (texto no vacío, objeto o true). Con parámetro "Inverse", al revés.</summary>
public sealed class PresenceConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var present = value switch
        {
            null => false,
            bool flag => flag,
            string text => text.Length > 0,
            _ => true,
        };
        return present != (parameter as string == "Inverse") ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Enlaza un grupo de botones de opción con un valor enumerado.</summary>
public sealed class ChoiceConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Equals(value, parameter);

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? parameter : Binding.DoNothing;
}
