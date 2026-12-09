using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace Captura
{
    /// <summary>
    /// Converter that returns TextDecorations with strikethrough when the input is false (inverse).
    /// Used to show strikethrough on unavailable codec items in the video encoder dropdown.
    /// </summary>
    public class InverseBoolToLineThroughConverter : IValueConverter
    {
        static readonly TextDecorationCollection EmptyCollection = new TextDecorationCollection();
        static readonly TextDecorationCollection LineThroughCollection;

        static InverseBoolToLineThroughConverter()
        {
            var pen = new Pen(Brushes.Black, 1.0);
            var lineThrough = new TextDecoration(
                TextDecorationLocation.Strikethrough,
                pen,
                1.0,
                TextDecorationUnit.Pixel,
                TextDecorationUnit.Pixel);
            LineThroughCollection = new TextDecorationCollection { lineThrough };
        }

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is bool b)
            {
                return b ? (TextDecorationCollection)EmptyCollection : LineThroughCollection;
            }

            return EmptyCollection;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }
}