using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using BatchPrint.Core.Enums;

namespace BatchPrint.App.Converters;

/// <summary>文件类型 → 颜色（PRD 36.3）</summary>
public sealed class TypeToBrushConverter : IValueConverter
{
    public static TypeToBrushConverter Instance { get; } = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var brush = value switch
        {
            DocumentType.Pdf => "#D32F2F",
            DocumentType.Word => "#1565C0",
            DocumentType.Excel => "#2E7D32",
            DocumentType.PowerPoint => "#EF6C00",
            DocumentType.Image => "#6A1B9A",
            DocumentType.Text => "#757575",
            _ => "#9E9E9E",
        };
        return new SolidColorBrush((Color)ColorConverter.ConvertFromString(brush));
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>布尔 → 透明度（禁用文件显示变淡）</summary>
public sealed class BooleanToDoubleConverter : IValueConverter
{
    public static BooleanToDoubleConverter Instance { get; } = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is true ? 1.0 : 0.45;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>布尔 → 可见性</summary>
public sealed class BoolToVisibilityConverter : IValueConverter
{
    public static BoolToVisibilityConverter Instance { get; } = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is true ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>状态枚举 → 状态色（PRD 36.2）</summary>
public sealed class StatusToBrushConverter : IValueConverter{
    public static StatusToBrushConverter Instance { get; } = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var color = value switch
        {
            PrintJobStatus.QueueCompleted => "#2E7D32",
            PrintJobStatus.Failed => "#D32F2F",
            PrintJobStatus.Paused => "#FBC02D",
            PrintJobStatus.Cancelled => "#616161",
            PrintJobStatus.Printing or PrintJobStatus.Submitting => "#1E88E5",
            _ => "#9E9E9E",
        };
        return new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
