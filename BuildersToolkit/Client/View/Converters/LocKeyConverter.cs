using System;
using System.Globalization;
using Acrux.Data.Converters;
using VRage;
using VRage.Utils;

namespace BuildersToolkit.Client.View.Converters
{
    /// <summary>
    /// A bound value's localized text: the MyTexts entry named ConverterParameter + value (the mod's own in
    /// Data/Localization/MyTexts.resx). An empty value looks up ConverterParameter + "None". Without an entry, the value
    /// itself with its underscores as spaces.
    /// </summary>
    public sealed class LocKeyConverter : IValueConverter
    {
        /// <summary>The resource key views register it under.</summary>
        public const string KEY = "LocKey";

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            string text = value as string ?? "";
            string key = (parameter as string ?? "") + (text.Length == 0 ? "None" : text);
            string found = MyTexts.Get(MyStringId.GetOrCompute(key)).ToString();
            return found != key ? found : text.Replace('_', ' ');
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }
}
