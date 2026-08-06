using System.IO;
using BatchPrint.Core.Enums;
using BatchPrint.Core.Models;
using Microsoft.Extensions.Logging;

namespace BatchPrint.Office;

/// <summary>
/// WPS Office COM 转换（WPS 文字/表格/演示 → PDF）。
/// WPS 对象模型与 Microsoft Office 高度兼容：ExportAsFixedFormat 优先，
/// 老版本不支持时回退 SaveAs PDF 格式。必须在独立进程（Worker）中运行（PRD 16.4 COM 隔离）。
/// 全部通过 dynamic 晚绑定调用，不依赖任何 Interop 程序集。
/// </summary>
public sealed class WpsConverter
{
    private readonly ILogger<WpsConverter> _logger;

    // WPS 兼容枚举值
    private const int WdExportFormatPdf = 17;      // Word/文字
    private const int WdExportOptimizeForPrint = 0;
    private const int WdExportRangeAll = 0;
    private const int WdExportItemDocumentContent = 0;
    private const int WdExportCreateNoBookmarks = 0;
    private const int XlTypePdf = 0;               // Excel/表格
    private const int PpSaveAsPdf = 32;            // PowerPoint/演示

    public WpsConverter(ILogger<WpsConverter> logger) => _logger = logger;

    public bool CanConvert(DocumentType type) => WpsDetector.GetWpsType(type) != null;

    /// <summary>转换 WPS 文档为 PDF，返回输出路径</summary>
    public string ConvertToPdf(string inputPath, DocumentType type, FilePrintSettings settings, string outputDir)
    {
        return type switch
        {
            DocumentType.Word => ConvertWord(inputPath, outputDir),
            DocumentType.Excel => ConvertExcel(inputPath, settings, outputDir),
            DocumentType.PowerPoint => ConvertPowerPoint(inputPath, outputDir),
            _ => throw new NotSupportedException($"WPS 转换不支持类型 {type}"),
        };
    }

    private string ConvertWord(string inputPath, string outputDir)
    {
        dynamic? app = null;
        dynamic? doc = null;
        try
        {
            var type = WpsDetector.GetWpsType(DocumentType.Word)
                ?? throw new InvalidOperationException("未安装 WPS 文字");
            app = Activator.CreateInstance(type);
            app.Visible = false;
            app.DisplayAlerts = 0;
            TrySetProperty(app, "AutomationSecurity", 3); // 禁用宏（部分 WPS 版本不支持，忽略）

            doc = app.Documents.Open(FileName: inputPath, ReadOnly: true, AddToRecentFiles: false, Visible: false);
            var pdfPath = Path.Combine(outputDir, $"{Guid.NewGuid():N}.pdf");

            try
            {
                doc.ExportAsFixedFormat(pdfPath, WdExportFormatPdf, false, WdExportOptimizeForPrint,
                    WdExportRangeAll, 1, int.MaxValue, WdExportItemDocumentContent,
                    true, true, WdExportCreateNoBookmarks, true, true, false);
            }
            catch
            {
                // 老版本 WPS 回退 SaveAs PDF
                _logger.LogDebug("WPS 文字 ExportAsFixedFormat 失败，回退 SaveAs PDF");
                doc.SaveAs(pdfPath, WdExportFormatPdf);
            }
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
            var type = WpsDetector.GetWpsType(DocumentType.Excel)
                ?? throw new InvalidOperationException("未安装 WPS 表格");
            app = Activator.CreateInstance(type);
            app.Visible = false;
            app.DisplayAlerts = 0;

            wb = app.Workbooks.Open(Filename: inputPath, ReadOnly: true, AddToMru: false);
            var pdfPath = Path.Combine(outputDir, $"{Guid.NewGuid():N}.pdf");

            // 页面设置（PRD 7.3）：一页宽 / 一页高 / 缩放单页
            var width = settings.Excel.FitToPageWidth ? 1 : 0;
            var height = settings.Excel.FitToPageHeight ? 1 : 0;
            if (width > 0 || height > 0)
            {
                foreach (var ws in wb.Worksheets)
                {
                    ws.PageSetup.FitToPagesWide = width;
                    ws.PageSetup.FitToPagesHigh = height;
                }
            }

            try
            {
                wb.ExportAsFixedFormat(XlTypePdf, pdfPath);
            }
            catch
            {
                // 老版本 WPS 表格回退 SaveAs PDF
                _logger.LogDebug("WPS 表格 ExportAsFixedFormat 失败，回退 SaveAs PDF");
                wb.SaveAs(pdfPath, XlTypePdf);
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

    private string ConvertPowerPoint(string inputPath, string outputDir)
    {
        dynamic? app = null;
        dynamic? pres = null;
        try
        {
            var type = WpsDetector.GetWpsType(DocumentType.PowerPoint)
                ?? throw new InvalidOperationException("未安装 WPS 演示");
            app = Activator.CreateInstance(type);
            app.Visible = false;

            pres = app.Presentations.Open(inputPath, ReadOnly: true, Untitled: false, WithWindow: false);
            var pdfPath = Path.Combine(outputDir, $"{Guid.NewGuid():N}.pdf");

            try
            {
                pres.ExportAsFixedFormat(pdfPath, 2); // ppFixedFormatTypePDF = 2
            }
            catch
            {
                // 老版本 WPS 演示回退 SaveAs PDF（ppSaveAsPDF = 32）
                _logger.LogDebug("WPS 演示 ExportAsFixedFormat 失败，回退 SaveAs PDF");
                pres.SaveAs(pdfPath, PpSaveAsPdf);
            }
            return pdfPath;
        }
        finally
        {
            try { if (pres != null) pres.Close(); } catch { }
            try { if (app != null) app.Quit(); } catch { }
            GC.Collect(); GC.WaitForPendingFinalizers();
        }
    }

    private static void TrySetProperty(dynamic obj, string name, object value)
    {
        try { obj[name] = value; } catch { }
    }
}
