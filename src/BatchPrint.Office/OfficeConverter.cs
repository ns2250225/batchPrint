using System.Reflection;
using System.Runtime.InteropServices;
using BatchPrint.Core.Enums;
using BatchPrint.Core.Models;
using Microsoft.Extensions.Logging;
using Excel = Microsoft.Office.Interop.Excel;
using Word = Microsoft.Office.Interop.Word;

namespace BatchPrint.Office;

/// <summary>Office COM 转换（PRD 16.1 第一层：Microsoft Office 原生处理）。
/// 注意：必须在独立进程（Worker）中运行，避免主进程崩溃与 COM 残留（PRD 16.4）。
/// 为避免依赖 Microsoft.Office.Core 程序集（MsoAutomationSecurity / MsoTriState），
/// 相关值通过反射或字面量 0（可隐式转为枚举）设置。</summary>
public sealed class OfficeConverter
{
    private readonly ILogger<OfficeConverter> _logger;
    public const string WordProgId = "Word.Application";
    public const string ExcelProgId = "Excel.Application";
    public const string PowerPointProgId = "PowerPoint.Application";

    // msoAutomationSecurityForceDisable = 3（禁用宏，PRD 26.2）
    private const int MsoAutomationSecurityForceDisable = 3;

    public OfficeConverter(ILogger<OfficeConverter> logger) => _logger = logger;

    public bool CanConvert(DocumentType type) => type switch
    {
        DocumentType.Word => OfficeDetector.IsWordInstalled(),
        DocumentType.Excel => OfficeDetector.IsExcelInstalled(),
        DocumentType.PowerPoint => OfficeDetector.IsPowerPointInstalled(),
        _ => false,
    };

    /// <summary>转换 Office 文件为 PDF，返回输出路径</summary>
    public string ConvertToPdf(string inputPath, DocumentType type, FilePrintSettings settings, string outputDir)
    {
        return type switch
        {
            DocumentType.Word => ConvertWord(inputPath, settings, outputDir),
            DocumentType.Excel => ConvertExcel(inputPath, settings, outputDir),
            DocumentType.PowerPoint => ConvertPowerPoint(inputPath, settings, outputDir),
            _ => throw new NotSupportedException($"Office 转换不支持类型 {type}"),
        };
    }

    private string ConvertWord(string inputPath, FilePrintSettings settings, string outputDir)
    {
        Word.Application? app = null;
        Word.Document? doc = null;
        try
        {
            app = new Word.Application { Visible = false, DisplayAlerts = Word.WdAlertLevel.wdAlertsNone };
            SetProperty(app, "AutomationSecurity", MsoAutomationSecurityForceDisable);

            doc = app.Documents.Open(inputPath, ReadOnly: true, AddToRecentFiles: false, Visible: false);
            var pdfPath = Path.Combine(outputDir, $"{Guid.NewGuid():N}.pdf");

            var kind = PageRangeKindOf(settings.PageRange);
            if (kind is PageRangeKind.Custom or PageRangeKind.Odd or PageRangeKind.Even)
            {
                doc.ExportAsFixedFormat(pdfPath, Word.WdExportFormat.wdExportFormatPDF, false,
                    Word.WdExportOptimizeFor.wdExportOptimizeForPrint,
                    Word.WdExportRange.wdExportFromTo, 1, int.MaxValue, Word.WdExportItem.wdExportDocumentContent,
                    true, true, Word.WdExportCreateBookmarks.wdExportCreateNoBookmarks, true, true, false);
                return pdfPath;
            }

            doc.ExportAsFixedFormat(pdfPath, Word.WdExportFormat.wdExportFormatPDF, false,
                Word.WdExportOptimizeFor.wdExportOptimizeForPrint,
                Word.WdExportRange.wdExportAllDocument, 1, int.MaxValue, Word.WdExportItem.wdExportDocumentContent,
                true, true, Word.WdExportCreateBookmarks.wdExportCreateNoBookmarks, true, true, false);
            return pdfPath;
        }
        finally
        {
            if (doc != null) { try { doc.Close(false); } catch { } Marshal.FinalReleaseComObject(doc); }
            if (app != null) { try { app.Quit(); } catch { } Marshal.FinalReleaseComObject(app); }
            GC.Collect(); GC.WaitForPendingFinalizers();
        }
    }

    private string ConvertExcel(string inputPath, FilePrintSettings settings, string outputDir)
    {
        Excel.Application? app = null;
        Excel.Workbook? wb = null;
        try
        {
            app = new Excel.Application { Visible = false, DisplayAlerts = false };
            SetProperty(app, "AutomationSecurity", MsoAutomationSecurityForceDisable);
            wb = app.Workbooks.Open(inputPath, ReadOnly: true, UpdateLinks: 0);

            var ex = settings.Excel;
            ApplyExcelPageSetup(wb, ex, settings.Orientation);

            var pdfPath = Path.Combine(outputDir, $"{Guid.NewGuid():N}.pdf");
            Excel.XlFixedFormatQuality quality = Excel.XlFixedFormatQuality.xlQualityStandard;
            if (ex.PrintScope == ExcelPrintScope.ActiveSheet)
            {
                ((Excel.Worksheet)wb.ActiveSheet).ExportAsFixedFormat(Excel.XlFixedFormatType.xlTypePDF, pdfPath, quality, true, false);
            }
            else
            {
                wb.ExportAsFixedFormat(Excel.XlFixedFormatType.xlTypePDF, pdfPath, quality, true, false);
            }
            return pdfPath;
        }
        finally
        {
            if (wb != null) { try { wb.Close(false); } catch { } Marshal.FinalReleaseComObject(wb); }
            if (app != null) { try { app.Quit(); } catch { } Marshal.FinalReleaseComObject(app); }
            GC.Collect(); GC.WaitForPendingFinalizers();
        }
    }

    private void ApplyExcelPageSetup(Excel.Workbook wb, ExcelPrintSettings ex, OrientationMode orientation)
    {
        foreach (Excel.Worksheet ws in wb.Worksheets)
        {
            if (ws.Visible != Excel.XlSheetVisibility.xlSheetVisible) continue;
            try
            {
                var ps = ws.PageSetup;
                if (orientation == OrientationMode.Landscape) ps.Orientation = Excel.XlPageOrientation.xlLandscape;
                else if (orientation == OrientationMode.Portrait) ps.Orientation = Excel.XlPageOrientation.xlPortrait;

                if (ex.FitToSinglePage)
                {
                    ps.Zoom = false;
                    ps.FitToPagesWide = 1;
                    ps.FitToPagesTall = 1;
                }
                else if (ex.FitToPageWidth)
                {
                    ps.Zoom = false;
                    ps.FitToPagesWide = 1;
                    ps.FitToPagesTall = 0;
                }
                else if (ex.FitToPageHeight)
                {
                    ps.Zoom = false;
                    ps.FitToPagesTall = 1;
                    ps.FitToPagesWide = 0;
                }
                else
                {
                    ps.Zoom = true;
                }

                ps.PrintGridlines = ex.PrintGridLines;
                ps.PrintHeadings = ex.PrintHeadings;
                if (!string.IsNullOrEmpty(ex.PrintArea)) ws.PageSetup.PrintArea = ex.PrintArea;
            }
            catch { /* 单个工作表设置失败不影响整体 */ }
        }
    }

    private string ConvertPowerPoint(string inputPath, FilePrintSettings settings, string outputDir)
    {
        // 使用 dynamic 避免对 office.dll（MsoTriState）的程序集依赖
        dynamic? app = null;
        dynamic? pres = null;
        try
        {
            var type = Type.GetTypeFromProgID("PowerPoint.Application")
                ?? throw new InvalidOperationException("未安装 Microsoft PowerPoint");
            app = Activator.CreateInstance(type);
            // Open(FileName, ReadOnly=msoFalse(0), Untitled=msoFalse(0), WithWindow=msoFalse(0))
            pres = app.Presentations.Open(inputPath, 0, 0, 0);
            var pdfPath = Path.Combine(outputDir, $"{Guid.NewGuid():N}.pdf");
            var pp = settings.PowerPoint;

            dynamic printOptions = pres.PrintOptions;
            // 清空并重建打印范围
            try
            {
                while (printOptions.Ranges.Count > 0) printOptions.Ranges.Remove(1);
            }
            catch { }
            printOptions.Ranges.Add(1, pres.Slides.Count);

            // PpPrintOutputType：Slides=1, NotesPages=5, Outline=6
            var outputType = pp.HandoutMode switch
            {
                SlideHandoutMode.NotesPage => 5,
                SlideHandoutMode.Outline => 6,
                _ => 1,
            };
            printOptions.OutputType = outputType;
            printOptions.FrameSlides = pp.DrawSlideFrame ? -1 : 0; // msoTrue=-1 / msoFalse=0
            if (pp.Grayscale) printOptions.PrintColorType = 2;          // ppPrintBlackAndWhite
            else if (pp.PureBlackWhite) printOptions.PrintColorType = 3; // ppPrintPureBlackAndWhite

            // ExportAsFixedFormat(Path, Intent=Print(2), Type=PDF(2), PrintActiveSlide=0,
            //   HandoutOrder=HorizontalFirst(2), OutputType, OutputFileName=0, PrintToFile=0,
            //   IncludeDocProps=0, KeepIRMSettings=0, PrintRange=All(1))
            pres.ExportAsFixedFormat(pdfPath, 2, 2, 0, 2, outputType, 0, 0, 0, 0, 1);
            return pdfPath;
        }
        finally
        {
            try { if (pres != null) pres.Close(); } catch { }
            try { if (app != null) app.Quit(); } catch { }
            GC.Collect(); GC.WaitForPendingFinalizers();
        }
    }

    private static PageRangeKind PageRangeKindOf(string range)
    {
        if (string.IsNullOrWhiteSpace(range) || range.Equals("all", StringComparison.OrdinalIgnoreCase)) return PageRangeKind.All;
        if (range.Equals("odd", StringComparison.OrdinalIgnoreCase)) return PageRangeKind.Odd;
        if (range.Equals("even", StringComparison.OrdinalIgnoreCase)) return PageRangeKind.Even;
        if (range.Equals("reverse", StringComparison.OrdinalIgnoreCase)) return PageRangeKind.Reverse;
        return PageRangeKind.Custom;
    }

    private static void SetProperty(object target, string name, object value)
    {
        target.GetType().InvokeMember(name, BindingFlags.SetProperty, null, target, new[] { value });
    }
}
