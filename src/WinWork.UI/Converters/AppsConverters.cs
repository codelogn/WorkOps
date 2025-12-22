using System;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace WinWork.UI.Converters;

/// <summary>
/// Converts boolean to status text
/// </summary>
public class BoolToStatusConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is bool isEnabled)
        {
            return isEnabled ? "Enabled" : "Disabled";
        }
        return "Unknown";
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

/// <summary>
/// Converts boolean to color brush
/// </summary>
public class BoolToColorConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is bool isEnabled)
        {
            return isEnabled 
                ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#5cb85c")) 
                : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#d9534f"));
        }
        return Brushes.Gray;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

/// <summary>
/// Converts status string to color brush
/// </summary>
public class StatusToColorConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is string status)
        {
            return status.ToLower() switch
            {
                "success" => new SolidColorBrush((Color)ColorConverter.ConvertFromString("#5cb85c")),
                "failed" => new SolidColorBrush((Color)ColorConverter.ConvertFromString("#d9534f")),
                "running" => new SolidColorBrush((Color)ColorConverter.ConvertFromString("#f0ad4e")),
                "cancelled" => new SolidColorBrush((Color)ColorConverter.ConvertFromString("#777777")),
                _ => new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0078d4"))
            };
        }
        return Brushes.Gray;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}
