using System.Printing;
using BatchPrint.Core.Enums;
using BatchPrint.Core.Models;
using BatchPrint.Core.Services;

namespace BatchPrint.Printing;

/// <summary>标准纸张尺寸表（毫米）</summary>
public static class PaperSizes
{
    private static readonly Dictionary<string, (double W, double H)> Mm = new(StringComparer.OrdinalIgnoreCase)
    {
        ["A0"] = (841, 1189), ["A1"] = (594, 841), ["A2"] = (420, 594), ["A3"] = (297, 420),
        ["A4"] = (210, 297), ["A5"] = (148, 210), ["A6"] = (105, 148),
        ["B4"] = (250, 353), ["B5"] = (176, 250),
        ["Letter"] = (215.9, 279.4), ["Legal"] = (215.9, 355.6), ["Executive"] = (184.1, 266.7),
        ["Tabloid"] = (279.4, 431.8), ["Statement"] = (139.7, 215.9),
        ["Envelope"] = (110, 220), ["Envelope DL"] = (110, 220),
    };

    public static double MmToDiu(double mm) => mm / 25.4 * 96.0;

    public static (double W, double H) GetSizeMm(string name, double fallbackW = 210, double fallbackH = 297)
    {
        var key = name;
        if (key.StartsWith("自定义", StringComparison.Ordinal))
        {
            var nums = System.Text.RegularExpressions.Regex.Matches(key, @"\d+(\.\d+)?");
            if (nums.Count >= 2 &&
                double.TryParse(nums[0].Value, out var w) &&
                double.TryParse(nums[1].Value, out var h))
                return (w, h);
        }
        return Mm.TryGetValue(key, out var size) ? size : (fallbackW, fallbackH);
    }
}

/// <summary>把打印参数转换为 System.Printing.PrintTicket（PRD 15 / 19）</summary>
public static class PrintTicketBuilder
{
    public static PrintTicket Build(PrintQueue queue, ValidatedPrintTicket t)
    {
        var ticket = queue.DefaultPrintTicket.Clone();
        try { if (ticket.PageMediaSize != null) ticket.PageMediaSize = ToPageMediaSize(t.PaperSize); } catch { }
        try { if (ticket.Duplexing != null) ticket.Duplexing = t.Duplex switch
        {
            DuplexMode.OneSided => Duplexing.OneSided,
            DuplexMode.TwoSidedLongEdge => Duplexing.TwoSidedLongEdge,
            DuplexMode.TwoSidedShortEdge => Duplexing.TwoSidedShortEdge,
            _ => Duplexing.OneSided,
        }; } catch { }
        try { if (ticket.OutputColor != null) ticket.OutputColor = t.Color switch
        {
            ColorMode.Color => OutputColor.Color,
            _ => OutputColor.Grayscale,
        }; } catch { }
        try { if (ticket.PageOrientation != null) ticket.PageOrientation = t.Orientation switch
        {
            OrientationMode.Portrait => PageOrientation.Portrait,
            OrientationMode.Landscape => PageOrientation.Landscape,
            _ => PageOrientation.Portrait,
        }; } catch { }
        try { ticket.CopyCount = Math.Max(1, t.Copies); } catch { }
        try { if (ticket.Collation != null) ticket.Collation = t.Collate ? Collation.Collated : Collation.Uncollated; } catch { }
        try
        {
            if (ticket.PageResolution != null)
            {
                var quality = t.Quality switch
                {
                    PrintQualityMode.Draft => PageQualitativeResolution.Draft,
                    PrintQualityMode.High => PageQualitativeResolution.High,
                    _ => PageQualitativeResolution.Normal,
                };
                if (t.Dpi is int dpi) ticket.PageResolution = new PageResolution(dpi, dpi, quality);
                else ticket.PageResolution = new PageResolution(quality);
            }
        } catch { }
        try
        {
            if (ticket.InputBin != null && !string.IsNullOrEmpty(t.PaperSource))
                ticket.InputBin = t.PaperSource switch
                {
                    "自动选择" => InputBin.AutoSelect,
                    "主纸盒" => InputBin.Cassette,
                    "手送纸盒" => InputBin.Manual,
                    "牵引送纸" => InputBin.Tractor,
                    _ => InputBin.AutoSelect,
                };
        } catch { }
        return ticket;
    }

    public static PageMediaSize ToPageMediaSize(string name)
    {
        return name.ToUpperInvariant() switch
        {
            "A0" => new PageMediaSize(PageMediaSizeName.ISOA0),
            "A1" => new PageMediaSize(PageMediaSizeName.ISOA1),
            "A2" => new PageMediaSize(PageMediaSizeName.ISOA2),
            "A3" => new PageMediaSize(PageMediaSizeName.ISOA3),
            "A4" => new PageMediaSize(PageMediaSizeName.ISOA4),
            "A5" => new PageMediaSize(PageMediaSizeName.ISOA5),
            "A6" => new PageMediaSize(PageMediaSizeName.ISOA6),
            "B4" => new PageMediaSize(PageMediaSizeName.ISOB4),
            "LETTER" => new PageMediaSize(PageMediaSizeName.NorthAmericaLetter),
            "LEGAL" => new PageMediaSize(PageMediaSizeName.NorthAmericaLegal),
            "EXECUTIVE" => new PageMediaSize(PageMediaSizeName.NorthAmericaExecutive),
            "TABLOID" => new PageMediaSize(PageMediaSizeName.NorthAmericaTabloid),
            _ => ToCustomMediaSize(name),
        };
    }

    private static PageMediaSize ToCustomMediaSize(string name)
    {
        var (w, h) = PaperSizes.GetSizeMm(name);
        // 1/96 英寸 DIU
        return new PageMediaSize(PaperSizes.MmToDiu(w), PaperSizes.MmToDiu(h));
    }
}
