using System.Globalization;

namespace MyToolkit.Converters;

/// <summary>A 0..1 share as a star-sized <see cref="GridLength"/>, so two columns bound to a share and its remainder draw a proportional bar. Out-of-range and missing values count as 0 or 1.</summary>
public sealed class ShareToStarConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => new GridLength(Share(value), GridUnitType.Star);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();

    /// <summary>The share as a number between 0 and 1.</summary>
    public static double Share(object? value) => value switch
    {
        double d when double.IsFinite(d) => Math.Clamp(d, 0, 1),
        float f when float.IsFinite(f) => Math.Clamp(f, 0, 1),
        _ => 0,
    };
}
