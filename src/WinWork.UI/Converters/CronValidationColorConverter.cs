using System;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace WinWork.UI.Converters;

/// <summary>
/// Converts cron validation message to appropriate color
/// </summary>
public class CronValidationColorConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var message = value as string;
        
        if (string.IsNullOrWhiteSpace(message))
            return Brushes.Transparent;
        
        if (message.StartsWith("✓"))
            return new SolidColorBrush(Color.FromRgb(76, 175, 80)); // Green
        
        if (message.StartsWith("❌"))
            return new SolidColorBrush(Color.FromRgb(244, 67, 54)); // Red
        
        return Brushes.White;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}
