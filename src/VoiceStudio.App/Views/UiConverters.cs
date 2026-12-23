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

/// <summary>Hiện khi có giá trị: true, chuỗi khác rỗng hoặc đối tượng khác null. Tham số "not" để đảo lại.</summary>
public sealed class ShowWhenConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var on = value switch
        {
            null => false,
            bool b => b,
            string s => !string.IsNullOrWhiteSpace(s),
            int n => n > 0,
            _ => true
        };
        return on != (parameter as string == "not") ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}

public sealed class ColorToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var brush = new SolidColorBrush(value is Color c ? c : Colors.Transparent);
        brush.Freeze();
        return brush;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}

/// <summary>Chọn khóa màu theo mức độ của một mục kiểm tra máy.</summary>
public sealed class HealthSeverityToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        Application.Current?.TryFindResource(value switch
        {
            HealthSeverity.ActionRequired => "DangerBrush",
            HealthSeverity.Warning => "WarnBrush",
            _ => "GoodBrush"
        }) ?? Brushes.Gray;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}
