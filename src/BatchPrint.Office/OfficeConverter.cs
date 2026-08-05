using System.Reflection;
using System.Runtime.InteropServices;
using BatchPrint.Core.Enums;
using BatchPrint.Core.Models;
using Microsoft.Extensions.Logging;

namespace BatchPrint.Office;

/// <summary>Office COM 转换（PRD 16.1 第一层：Microsoft Office 原生处理）。
/// 注意：必须在独立进程（Worker）中运行，避免主进程崩溃与 COM 残留（PRD 16.4）。
/// 全部通过 dynamic（COM 晚绑定）调用，不引用 Microsoft.Office.Interop.* 程序集，
/// 避免未安装 Office 的机器上因缺失 office.dll（Microsoft.Office.Core）而加载失败。
/// 枚举值来自 Interop 程序集反射（WdExportFormat.PDF=17 等），dynamic 传 int 由 COM 自动转枚举。</summary>
public sealed class OfficeConverter
{
    private readonly ILogger<OfficeConverter> _logger;
    public const string WordProgId = "Word.Application";
    public const string ExcelProgId = "Excel.Application";
    public const string PowerPointProgId = "PowerPoint.Application";

    // msoAutomationSecurityForceDisable = 3（禁用宏，PRD 26.2）
    private const int MsoAutomationSecurityForceDisable = 3;

    // Word 枚举值（Microsoft.Office.Interop.Word）
    private const int WdExportFormatPdf = 17;
    private const int WdExportOptimizeForPrint = 0;
    private const int WdExportRangeAll = 0;
    private const int WdExportItemDocumentContent = 0;
    private const int WdExportCreateNoBookmarks = 0;

    // Excel 枚举值（Microsoft.Office.Interop.Excel）
    private const int XlTypePdf = 0;
    private const int XlQualityStandard = 0;
    private const int XlOrientationPortrait = 1;
    private const int XlOrientationLandscape = 2;
    private const int XlSheetVisible = -1;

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
            DocumentType.Word => ConvertWord(inputPath, outputDir),
            DocumentType.Excel => ConvertExcel(inputPath, settings, outputDir),
            DocumentType.PowerPoint => ConvertPowerPoint(inputPath, settings, outputDir),
            _ => throw new NotSupportedException($"Office 转换不支持类型 {type}"),
        };
    }

    private string ConvertWord(string inputPath, string outputDir)
    {
        dynamic? app = null;
        dynamic? doc = null;
        try
        {
            var type = Type.GetTypeFromProgID(WordProgId)
                ?? throw new InvalidOperationException("未安装 Microsoft Word");
            app = Activator.CreateInstance(type);
            app.Visible = false;
            app.DisplayAlerts = 0; // wdAlertsNone
            SetProperty(app, "AutomationSecurity", MsoAutomationSecurityForceDisable);

            doc = app.Documents.Open(FileName: inputPath, ReadOnly: true, AddToRecentFiles: false, Visible: false);
            var pdfPath = Path.Combine(outputDir, $"{Guid.NewGuid():N}.pdf");

            // 页码过滤（PRD 15.2）：转换层全量导出，页码范围由打印渲染管线统一过滤
            doc.ExportAsFixedFormat(pdfPath, WdExportFormatPdf, false, WdExportOptimizeForPrint,
                WdExportRangeAll, 1, int.MaxValue, WdExportItemDocumentContent,
                true, true, WdExportCreateNoBookmarks, true, true, false);
            return pdfPath;
        }
        finally
        {
            try { if (doc != null) doc.Close(false); } catch { }
            try { if (app != null) app.Quit(); } catch { }
            GC.Collect(); GC.WaitForPendingFinalizers();
        }
    }

    private string ConvertExcel(string inputPath, FilePrintSettings settings, string outputDir)
    {
        dynamic? app = null;
        dynamic? wb = null;
        try
        {
            var type = Type.GetTypeFromProgID(ExcelProgId)
                ?? throw new InvalidOperationException("未安装 Microsoft Excel");
            app = Activator.CreateInstance(type);
            app.Visible = false;
            app.DisplayAlerts = false;
            SetProperty(app, "AutomationSecurity", MsoAutomationSecurityForceDisable);

            wb = app.Workbooks.Open(inputPath, ReadOnly: true, UpdateLinks: 0);
            var ex = settings.Excel;
            ApplyExcelPageSetup(wb, ex, settings.Orientation);

            var pdfPath = Path.Combine(outputDir, $"{Guid.NewGuid():N}.pdf");
            if (ex.PrintScope == ExcelPrintScope.ActiveSheet)
            {
                dynamic ws = wb.ActiveSheet;
                ws.ExportAsFixedFormat(XlTypePdf, pdfPath, XlQualityStandard, true, false);
            }
            else
            {
                wb.ExportAsFixedFormat(XlTypePdf, pdfPath, XlQualityStandard, true, false);
            }
            return pdfPath;
        }
        finally
        {
            try { if (wb != null) wb.Close(false); } catch { }
            try { if (app != null) app.Quit(); } catch { }
            GC.Collect(); GC.WaitForPendingFinalizers();
        }
    }

    private void ApplyExcelPageSetup(dynamic wb, ExcelPrintSettings ex, OrientationMode orientation)
    {
        foreach (dynamic ws in wb.Worksheets)
        {
            try
            {
                if (ws.Visible != XlSheetVisible) continue; // 仅可见工作表
                dynamic ps = ws.PageSetup;
                if (orientation == OrientationMode.Landscape) ps.Orientation = XlOrientationLandscape;
                else if (orientation == OrientationMode.Portrait) ps.Orientation = XlOrientationPortrait;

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
                if (!string.IsNullOrEmpty(ex.PrintArea)) ps.PrintArea = ex.PrintArea;
            }
            catch { /* 单个工作表设置失败不影响整体 */ }
        }
    }

    private string ConvertPowerPoint(string inputPath, FilePrintSettings settings, string outputDir)
    {
        dynamic? app = null;
        dynamic? pres = null;
        try
        {
            var type = Type.GetTypeFromProgID(PowerPointProgId)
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

    private static void SetProperty(object target, string name, object value)
    {
        target.GetType().InvokeMember(name, BindingFlags.SetProperty, null, target, new[] { value });
    }
}
