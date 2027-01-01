using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace OneStepLess;

/// <summary>
/// 把 Window.ActualWidth 转成“是否处于紧凑卡片模式”的布尔值。
/// Threshold 以下（默认 900，两列卡片较窄时）返回 true，用于折叠卡片次要信息。
/// </summary>
public sealed class WidthThresholdConverter : IValueConverter
{
    public double Threshold { get; set; } = 900;

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var width = value is double d ? d : double.NaN;
        var threshold = Threshold;
        if (parameter is string s && double.TryParse(s, NumberStyles.Float, culture, out var parsed))
            threshold = parsed;
        return !double.IsNaN(width) && width <= threshold;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
