using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace StockManagerApp.Converters;

public class NegativeValueToBrushConverter : IValueConverter
{
    public Brush NegativeBrush { get; set; } = new SolidColorBrush(Color.FromRgb(0xB4, 0x23, 0x18));
    public Brush PositiveBrush { get; set; } = new SolidColorBrush(Color.FromRgb(0x11, 0x15, 0x12));

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value is int quantity && quantity < 0 ? NegativeBrush : PositiveBrush;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
