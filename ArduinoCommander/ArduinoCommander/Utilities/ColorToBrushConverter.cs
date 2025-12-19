using System;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace ArduinoCommander.Utilities
{
    public class ColorToBrushConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            try
            {
                if (value is Color color)
                {
                    return new SolidColorBrush(color);
                }

                if (value is string colorString)
                {
                    if (string.IsNullOrWhiteSpace(colorString))
                        return Brushes.Transparent;

                    var convertedColor = (Color)ColorConverter.ConvertFromString(colorString);
                    return new SolidColorBrush(convertedColor);
                }

                if (value is SolidColorBrush brush)
                {
                    return brush;
                }
            }
            catch (Exception)
            {
                // Игнорируем ошибки конвертации
            }

            return Brushes.Gray;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is SolidColorBrush brush)
            {
                return brush.Color;
            }

            if (value is Color color)
            {
                return color;
            }

            return Colors.Transparent;
        }
    }
}