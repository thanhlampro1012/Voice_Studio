using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using VoiceStudio.Core.Diagnostics;

namespace VoiceStudio.App.Views;

public sealed class InverseBoolConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is bool b ? !b : true;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is bool b ? !b : false;
}

public sealed class InverseBoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is true ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is not Visibility.Visible;
}

public sealed class HealthSeverityToBrushConverter : IValueConverter
{
    private static readonly SolidColorBrush OkBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x46, 0xB9, 0xA8)));
    private static readonly SolidColorBrush WarnBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xE5, 0xA9, 0x3C)));
    private static readonly SolidColorBrush ErrBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xE5, 0x53, 0x4B)));

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value switch
    {
        HealthSeverity.ActionRequired => ErrBrush,
        HealthSeverity.Warning => WarnBrush,
        _ => OkBrush
    };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;

    private static SolidColorBrush Freeze(SolidColorBrush brush)
    {
        brush.Freeze();
        return brush;
    }
}
