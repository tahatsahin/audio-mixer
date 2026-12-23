using System.Globalization;
using System.Windows.Data;

namespace AudioMix.Desktop;

public sealed class ChatMixPositionConverter : IValueConverter
{
    // The mixer stores Game percentage. The physical track increases toward Chat.
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        100d - (double)value;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        100d - (double)value;
}
