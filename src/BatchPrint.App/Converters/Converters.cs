using System.ComponentModel;
using System.Globalization;
using System.Text.RegularExpressions;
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

/// <summary>枚举 → 中文显示名（取 [Description]），未标注的枚举显示原值。值不变，仅影响显示。</summary>
public sealed class EnumDescriptionConverter : IValueConverter
{
    public static EnumDescriptionConverter Instance { get; } = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value == null) return string.Empty;
        var type = value.GetType();
        if (!type.IsEnum) return value.ToString() ?? string.Empty;
        var name = value.ToString() ?? string.Empty;
        var field = type.GetField(name);
        var desc = field?.GetCustomAttributes(typeof(DescriptionAttribute), false).FirstOrDefault() as DescriptionAttribute;
        return desc?.Description ?? name;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>打印选项字符串 → 中文显示（纸张/纸盒/介质，值不变）。ConvertBack 支持中文回写为原始英文值。</summary>
public sealed class PrintOptionChineseConverter : IValueConverter
{
    public static PrintOptionChineseConverter Instance { get; } = new();

    // 纸张大小
    private static readonly Dictionary<string, string> PaperMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Letter"] = "信纸", ["Legal"] = "法律用纸", ["Executive"] = "行政公文纸", ["Tabloid"] = "小报",
        ["Ledger"] = "对开纸", ["Statement"] = "半信纸", ["Folio"] = "对开", ["Quarto"] = "四开",
        ["Index4x6"] = "索引卡 4×6", ["Index5x8"] = "索引卡 5×8", ["Index3x5"] = "索引卡 3×5",
        ["USStandardFanfold"] = "标准连续纸", ["USLetter"] = "信纸", ["USLegal"] = "法律用纸",
        ["USLedger"] = "对开纸", ["JapanesePostcard"] = "日本明信片", ["JapaneseEnvelope"] = "日本信封",
        ["MonarchEnvelope"] = "Monarch 信封", ["PersonalEnvelope"] = "个人信封", ["Number10Envelope"] = "10 号信封",
        ["Number9Envelope"] = "9 号信封", ["Number11Envelope"] = "11 号信封", ["Number12Envelope"] = "12 号信封",
        ["B4Envelope"] = "B4 信封", ["B5Envelope"] = "B5 信封", ["C3Envelope"] = "C3 信封",
        ["C4Envelope"] = "C4 信封", ["C5Envelope"] = "C5 信封", ["C6Envelope"] = "C6 信封",
        ["DLEnvelope"] = "DL 信封", ["ISOB4"] = "B4", ["ISOB5"] = "B5",
        ["NorthAmericaLetter"] = "信纸", ["NorthAmericaLegal"] = "法律用纸",
        ["NorthAmericaExecutive"] = "行政公文纸", ["NorthAmericaTabloid"] = "小报",
        ["NorthAmericaLedger"] = "对开纸", ["NorthAmerica10x14"] = "10×14",
        ["NorthAmerica11x17"] = "11×17",
        // 能力名（驱动返回的 PageMediaSizeName 字符串）→ 用户友好显示
        ["ISOA0"] = "A0", ["ISOA1"] = "A1", ["ISOA2"] = "A2", ["ISOA3"] = "A3", ["ISOA4"] = "A4",
        ["ISOA5"] = "A5", ["ISOA6"] = "A6", ["ISOA7"] = "A7", ["ISOA8"] = "A8", ["ISOA9"] = "A9",
        ["ISOB4"] = "B4", ["ISOB5"] = "B5", ["JISB4"] = "B4", ["JISB5"] = "B5",
        ["NorthAmericaStatement"] = "半信纸", ["USLetter"] = "信纸", ["USLegal"] = "法律用纸",
        ["C5Envelope"] = "C5 信封", ["C6Envelope"] = "C6 信封", ["DLEnvelope"] = "DL 信封",
        ["B5Envelope"] = "B5 信封", ["Number10Envelope"] = "10 号信封",
        ["MonarchEnvelope"] = "Monarch 信封", ["PersonalEnvelope"] = "个人信封",
        ["JapanesePostcard"] = "日本明信片", ["JapaneseEnvelope"] = "日本信封",
    };

    // 纸盒/来源
    private static readonly Dictionary<string, string> SourceMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Automatically Select"] = "自动选择", ["Auto"] = "自动", ["Automatic"] = "自动",
        ["Auto Select"] = "自动选择", ["Printer default source"] = "打印机默认纸盒",
        ["Manual Feed"] = "手动送纸", ["Manual"] = "手动", ["Manual Feed Envelope"] = "手动送纸（信封）",
        ["Cassette"] = "纸盒", ["PaperTray"] = "纸盒", ["Tray"] = "纸盒",
        ["Envelope Feeder"] = "信封进纸器", ["Large Capacity"] = "大容量纸盒",
        ["LargeCapacity"] = "大容量纸盒", ["LCI"] = "大容量纸盒",
        ["Side"] = "侧纸盒", ["Top"] = "顶部纸盒", ["Middle"] = "中部纸盒", ["Bottom"] = "底部纸盒",
        ["Default"] = "默认", ["Unspecified"] = "未指定",
    };

    // 介质
    private static readonly Dictionary<string, string> MediaMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Plain"] = "普通纸", ["Plain Paper"] = "普通纸", ["Standard"] = "普通纸",
        ["Recycled"] = "再生纸", ["Recycled Paper"] = "再生纸", ["Bond"] = "证券纸",
        ["Transparency"] = "透明胶片", ["Label"] = "标签纸", ["Labels"] = "标签纸",
        ["Envelope"] = "信封", ["Envelopes"] = "信封", ["Cardstock"] = "卡纸", ["Card"] = "卡纸",
        ["Photo"] = "照片纸", ["Glossy"] = "光面纸", ["Glossy Paper"] = "光面纸",
        ["High Gloss"] = "高光纸", ["Matte"] = "哑光纸", ["Matte Paper"] = "哑光纸",
        ["Heavy"] = "重磅纸", ["Heavy Paper"] = "重磅纸", ["Thick"] = "厚纸",
        ["Light"] = "轻磅纸", ["Thin"] = "薄纸", ["Letterhead"] = "信头纸",
        ["Preprinted"] = "预印纸", ["Cotton"] = "棉纸", ["Color"] = "彩色纸",
        ["Color Paper"] = "彩色纸", ["Archive"] = "档案纸", ["Archival"] = "档案纸",
        ["Vellum"] = "羊皮纸", ["Watermark"] = "水印纸", ["Covers"] = "封面纸",
        ["Special"] = "特殊纸", ["Auto"] = "自动", ["Auto Select"] = "自动选择",
        ["Unspecified"] = "未指定", ["Default"] = "默认",
    };

    private static readonly Regex TrayNumber = new(@"^Tray\s+(\d+)$", RegexOptions.IgnoreCase);
    private static readonly Regex CassetteNumber = new(@"^Cassette\s+(\d+)$", RegexOptions.IgnoreCase);
    private static readonly Regex SizeFormat = new(@"^(\d+\.?\d*)\s*[xX×]\s*(\d+\.?\d*)$");

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string s || string.IsNullOrWhiteSpace(s)) return value?.ToString() ?? string.Empty;
        var kind = parameter?.ToString();
        var map = kind switch
        {
            "source" => SourceMap,
            "media" => MediaMap,
            _ => PaperMap,
        };
        if (map.TryGetValue(s.Trim(), out var hit)) return hit;

        // 纸盒 1 / 纸盒 2 等编号形式
        if (kind == "source")
        {
            var m = TrayNumber.Match(s.Trim());
            if (m.Success) return $"纸盒 {m.Groups[1].Value}";
            m = CassetteNumber.Match(s.Trim());
            if (m.Success) return $"纸盒 {m.Groups[1].Value}";
        }
        // 8.5 x 11 → 8.5×11（保留数字，统一乘号）
        var dim = SizeFormat.Match(s.Trim());
        if (dim.Success) return $"{dim.Groups[1].Value}×{dim.Groups[2].Value}";
        return s;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string s || string.IsNullOrWhiteSpace(s)) return value?.ToString() ?? string.Empty;
        var kind = parameter?.ToString();
        var map = kind switch
        {
            "source" => SourceMap,
            "media" => MediaMap,
            _ => PaperMap,
        };
        foreach (var (en, zh) in map)
        {
            if (string.Equals(zh, s.Trim(), StringComparison.OrdinalIgnoreCase)) return en;
        }
        // 纸盒 N → Tray N / Cassette N
        if (kind == "source" && s.StartsWith("纸盒", StringComparison.Ordinal))
        {
            var n = s.TrimStart("纸盒".ToCharArray()).Trim();
            if (int.TryParse(n, out var idx)) return $"Tray {idx}";
        }
        return s;
    }
}
