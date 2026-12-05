using System;
using System.Globalization;
using System.Windows;

namespace Captura
{
    public class NullToVisibilityConverter : OneWayConverter
    {
        public override object Convert(object Value, Type TargetType, object Parameter, CultureInfo Culture)
        {
            var result = Value != null;
            
            if (TargetType == typeof(Visibility))
                return result ? Visibility.Visible : Visibility.Collapsed;

            return result;
        }
    }
}