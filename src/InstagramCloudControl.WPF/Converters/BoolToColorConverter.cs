using System;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace InstagramCloudControl.WPF.Converters;

/// <summary>
/// 布尔值到颜色的转换器
/// </summary>
public class BoolToColorConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is bool boolValue)
        {
            string[] colors = parameter?.ToString()?.Split('|') ?? new[] { "#4CAF50", "#9E9E9E" };
            return boolValue ? new SolidColorBrush((Color)ColorConverter.ConvertFromString(colors[0])) 
                             : new SolidColorBrush((Color)ColorConverter.ConvertFromString(colors[1]));
        }
        return new SolidColorBrush((Color)ColorConverter.ConvertFromString("#9E9E9E"));
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

/// <summary>
/// 布尔值到可见性的转换器（带参数）
/// </summary>
public class BoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is bool boolValue)
        {
            string[] options = parameter?.ToString()?.Split('|') ?? new[] { "Visible", "Collapsed" };
            return boolValue ? options[0] : options[1];
        }
        return "Collapsed";
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}
