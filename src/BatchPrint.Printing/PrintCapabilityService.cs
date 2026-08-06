using System.Diagnostics;
using System.Printing;
using BatchPrint.Core.Enums;
using BatchPrint.Core.Models;
using BatchPrint.Core.Services;
using Microsoft.Extensions.Logging;

namespace BatchPrint.Printing;

/// <summary>打印能力服务（PRD 28.5 / 14.3 / 19 PrintTicket 验证与降级）</summary>
public sealed class PrintCapabilityService : IPrintCapabilityService
{
    private readonly ILogger<PrintCapabilityService> _logger;
    private readonly IPrinterDiscoveryService _discovery;

    public PrintCapabilityService(ILogger<PrintCapabilityService> logger, IPrinterDiscoveryService discovery)
    {
        _logger = logger;
        _discovery = discovery;
    }

    public PrinterCapabilities GetCapabilities(string printerName)
    {
        var caps = new PrinterCapabilities { PrinterName = printerName };
        try
        {
            using var queue = OpenQueue(printerName);
            queue.Refresh();
            var pc = queue.GetPrintCapabilities();
            if (pc == null)
            {
                caps.IsValid = false;
                caps.Error = "驱动未返回打印能力";
                return caps;
            }

            if (pc.PageMediaSizeCapability is { Count: > 0 })
            {
                foreach (var size in pc.PageMediaSizeCapability)
                {
                    var name = SizeName(size);
                    if (!string.IsNullOrEmpty(name) && !caps.PaperSizes.Contains(name, StringComparer.OrdinalIgnoreCase))
                        caps.PaperSizes.Add(name);
                }
            }
            caps.DefaultPaperSize = SizeName(queue.DefaultPrintTicket?.PageMediaSize) ?? caps.DefaultPaperSize;
            if (caps.PaperSizes.Count == 0) caps.PaperSizes.Add(caps.DefaultPaperSize);

            if (pc.InputBinCapability is { Count: > 0 })
            {
                foreach (var inputBin in pc.InputBinCapability)
                    caps.PaperSources.Add(BinName(inputBin));
            }
            caps.DefaultPaperSource = queue.DefaultPrintTicket?.InputBin is InputBin defaultBin ? BinName(defaultBin) : null;
            if (caps.PaperSources.Count == 0) caps.PaperSources.Add("自动选择");

            caps.SupportsColor = pc.OutputColorCapability is { Count: > 0 } c && c.Any(x => x == OutputColor.Color);
            caps.SupportsDuplex = pc.DuplexingCapability is { Count: > 0 } d &&
                                  d.Any(x => x is Duplexing.TwoSidedLongEdge or Duplexing.TwoSidedShortEdge);

            if (pc.PageResolutionCapability is { Count: > 0 })
            {
                foreach (var r in pc.PageResolutionCapability)
                {
                    var dpi = Math.Max(r.X ?? 0, r.Y ?? 0);
                    if (dpi > 0 && !caps.Resolutions.Contains(dpi)) caps.Resolutions.Add(dpi);
                }
            }

            caps.PrintQualities = new List<string> { "驱动默认", "草稿", "标准", "高质量" };
            caps.SupportsBorderless = pc.PageBorderlessCapability is { Count: > 0 } b && b.Any(x => x == PageBorderless.Borderless);
            caps.SupportsCollation = pc.CollationCapability is { Count: > 0 } col && col.Any(x => x == Collation.Collated);

            if (pc.PageMediaTypeCapability is { Count: > 0 })
                caps.MediaTypes = pc.PageMediaTypeCapability.Select(m => m.ToString()).ToList();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "获取打印机 {Printer} 能力失败", printerName);
            caps.IsValid = false;
            caps.Error = ex.Message;
        }
        return caps;
    }

    public ValidatedPrintTicket ValidateAndBuildTicket(string printerName, FilePrintSettings s)
    {
        var result = new ValidatedPrintTicket
        {
            PaperSize = s.PaperSize,
            PaperSource = s.PaperSource,
            MediaType = s.MediaType,
            Duplex = s.Duplex,
            Color = s.Color,
            Orientation = s.Orientation,
            Copies = s.Copies,
            Collate = s.Collate,
            Dpi = s.Dpi,
            Quality = s.Quality,
        };

        try
        {
            using var queue = OpenQueue(printerName);
            var pc = queue.GetPrintCapabilities();
            if (pc == null)
            {
                result.IsValid = false;
                result.ConflictingParameters.Add("驱动未返回打印能力");
                return result;
            }

            // 纸张验证与降级（PRD 19.2）：按实际尺寸选择最接近的可用纸张（而非固定 A4/首项）
            var supportedSizes = pc.PageMediaSizeCapability?.Select(SizeName).Where(n => !string.IsNullOrEmpty(n)).Cast<string>().ToList() ?? new();
            // 规范化：用户友好名（A5）与能力名（ISOA5）统一按 PageMediaSizeName 比较
            var reqSizeName = PrintTicketBuilder.ToPageMediaSize(s.PaperSize)?.PageMediaSizeName?.ToString();
            if (supportedSizes.Count > 0 && (string.IsNullOrEmpty(reqSizeName)
                || !supportedSizes.Contains(reqSizeName, StringComparer.OrdinalIgnoreCase)))
            {
                var (reqW, reqH) = GetPaperMm(s.PaperSize);
                var fallback = supportedSizes
                    .Select(n => (Name: n, Paper: GetPaperMm(n)))
                    .Where(x => x.Paper.W > 0)
                    .OrderBy(x => Math.Pow(x.Paper.W - reqW, 2) + Math.Pow(x.Paper.H - reqH, 2))
                    .Select(x => x.Name)
                    .FirstOrDefault() ?? supportedSizes[0];
                result.PaperSize = fallback;
                result.AdjustedParameters.Add($"纸张：{s.PaperSize} → {fallback}");
            }

            // 双面验证与降级
            var duplexOk = pc.DuplexingCapability is { Count: > 0 } d &&
                           s.Duplex switch
                           {
                               DuplexMode.OneSided => d.Contains(Duplexing.OneSided),
                               DuplexMode.TwoSidedLongEdge => d.Contains(Duplexing.TwoSidedLongEdge),
                               DuplexMode.TwoSidedShortEdge => d.Contains(Duplexing.TwoSidedShortEdge),
                               _ => true,
                           };
            if (!duplexOk && s.Duplex is DuplexMode.TwoSidedLongEdge or DuplexMode.TwoSidedShortEdge)
            {
                result.Duplex = DuplexMode.OneSided;
                result.AdjustedParameters.Add($"双面：{s.Duplex} → 单面");
            }

            // 彩色能力
            if (pc.OutputColorCapability is { Count: > 0 } colors)
            {
                if (s.Color == ColorMode.Color && !colors.Contains(OutputColor.Color))
                {
                    result.Color = ColorMode.Grayscale;
                    result.AdjustedParameters.Add("彩色：彩色 → 灰度");
                }
                if (s.Color == ColorMode.Grayscale && !colors.Contains(OutputColor.Grayscale))
                {
                    result.Color = ColorMode.Color;
                    result.AdjustedParameters.Add("彩色：灰度 → 彩色");
                }
            }

            // DPI 降级
            if (s.Dpi is int dpi && pc.PageResolutionCapability is { Count: > 0 } res)
            {
                var dpis = res.Select(r => Math.Max(r.X ?? 0, r.Y ?? 0)).Where(v => v > 0).OrderBy(v => v).ToList();
                if (dpis.Count > 0 && !dpis.Contains(dpi))
                {
                    var nearest = dpis.FirstOrDefault(v => v >= dpi);
                    if (nearest == 0) nearest = dpis[^1];
                    result.Dpi = nearest;
                    result.AdjustedParameters.Add($"分辨率：{dpi} DPI → {nearest} DPI");
                }
            }

            // 纸盒验证
            if (!string.IsNullOrEmpty(s.PaperSource) && pc.InputBinCapability is { Count: > 0 } bins)
            {
                var names = bins.Select(b => BinName(b)).ToList();
                if (!names.Contains(s.PaperSource, StringComparer.OrdinalIgnoreCase))
                {
                    result.PaperSource = queue.DefaultPrintTicket?.InputBin is InputBin b ? BinName(b) : null;
                    result.AdjustedParameters.Add($"纸盒：{s.PaperSource} → {result.PaperSource ?? "自动选择"}");
                }
            }

            result.TicketXml = BuildTicketXml(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "验证打印机 {Printer} 参数失败", printerName);
            result.IsValid = false;
            result.ConflictingParameters.Add(ex.Message);
        }
        return result;
    }

    private static string BuildTicketXml(ValidatedPrintTicket t)
    {
        // 仅作诊断摘要（PRD 33.3），实际打印时由 System.Printing 直接构造 PrintTicket
        return $"Paper={t.PaperSize};Duplex={t.Duplex};Color={t.Color};Orientation={t.Orientation};Copies={t.Copies};Dpi={t.Dpi}";
    }

    private static string? SizeName(PageMediaSize? s)
    {
        if (s == null) return null;
        if (s.PageMediaSizeName != null) return s.PageMediaSizeName.ToString();
        if (s.Width.HasValue && s.Height.HasValue)
            return $"自定义 {s.Width.Value / 96.0 * 25.4:F0}x{s.Height.Value / 96.0 * 25.4:F0}mm";
        return null;
    }

    /// <summary>常见纸型毫米尺寸（用于纸张降级时选择最接近的可用纸张；未知纸型返回 0）</summary>
    private static (double W, double H) GetPaperMm(string name)
    {
        return name.ToUpperInvariant() switch
        {
            "A0" or "ISOA0" => (841, 1189), "A1" or "ISOA1" => (594, 841), "A2" or "ISOA2" => (420, 594), "A3" or "ISOA3" => (297, 420),
            "A4" or "ISOA4" => (210, 297), "A5" or "ISOA5" => (148, 210), "A6" or "ISOA6" => (105, 148), "A7" or "ISOA7" => (74, 105),
            "A8" or "ISOA8" => (52, 74), "B4" or "ISOB4" => (250, 353), "B5" or "ISOB5" => (176, 250),
            "JISB4" => (257, 364), "JISB5" => (182, 257), "LETTER" or "NORTHAMERICALETTER" => (216, 279),
            "LEGAL" or "NORTHAMERICALEGAL" => (216, 356), "TABLOID" or "NORTHAMERICATABLOID" => (279, 432),
            "LEDGER" or "NORTHAMERICALEDGER" => (432, 279), "EXECUTIVE" or "NORTHAMERICAEXECUTIVE" => (184, 267),
            "STATEMENT" or "NORTHAMERICASTATEMENT" => (140, 216), "FOLIO" => (210, 330), "QUARTO" => (215, 275),
            _ => (0, 0),
        };
    }

    private static string BinName(InputBin? bin) => bin switch
    {
        InputBin.AutoSelect => "自动选择",
        InputBin.Cassette => "主纸盒",
        InputBin.Manual => "手送纸盒",
        InputBin.Tractor => "牵引送纸",
        _ => bin?.ToString() ?? "自动选择",
    };

    private static PrintQueue OpenQueue(string printerName)
    {
        var server = new LocalPrintServer();
        var queue = server.GetPrintQueue(printerName);
        return queue;
    }

    // ------- 驱动属性窗口（PRD 14.5）-------

    public void OpenPrinterPreferences(string printerName) => RunPrintUi("/e", printerName);

    public void OpenDriverProperties(string printerName) => RunPrintUi("/p", printerName);

    public void PrintTestPage(string printerName) => RunPrintUi("/k", printerName);

    public void OpenPrintQueue(string printerName)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"shell:PrintersFolder",
                UseShellExecute = true,
            });
            _ = printerName;
        }
        catch (Exception ex) { _logger.LogWarning(ex, "打开打印队列失败"); }
    }

    private static void RunPrintUi(string flag, string printerName)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "rundll32.exe",
                Arguments = $"printui.dll,PrintUIEntry {flag} /n \"{printerName}\"",
                UseShellExecute = true,
            });
        }
        catch { /* 用户取消或系统无响应时忽略 */ }
    }
}
