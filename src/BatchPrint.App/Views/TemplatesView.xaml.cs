using System.Windows.Controls;
using System.Globalization;
using System.Windows.Data;

namespace BatchPrint.App.Views;

public partial class TemplatesView : UserControl
{
    public TemplatesView() => InitializeComponent();
}

/// <summary>内置 → "内置" 标签</summary>
public sealed class StringFromBoolConverter : IValueConverter
{
    public static StringFromBoolConverter Instance { get; } = new();
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is true ? "内置" : "自定义";
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
