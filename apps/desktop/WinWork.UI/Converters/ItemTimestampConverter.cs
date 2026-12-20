using System;
using System.Globalization;
using System.Windows.Data;
using WinWork.Core.Utils;

namespace WinWork.UI.Converters;

public sealed class ItemTimestampConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is DateTime timestamp ? ItemTimestampFormatter.Format(timestamp) : string.Empty;
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
