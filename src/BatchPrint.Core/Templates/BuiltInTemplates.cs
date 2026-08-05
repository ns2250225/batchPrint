using BatchPrint.Core.Enums;
using BatchPrint.Core.Models;

namespace BatchPrint.Core.Templates;

/// <summary>内置参数模板（PRD 23.1）</summary>
public static class BuiltInTemplates
{
    public static IReadOnlyList<PrintTemplate> GetAll() => new[]
    {
        new PrintTemplate
        {
            Name = "普通办公",
            Description = "默认打印机、A4、单面、黑白、每张纸 1 页、标准质量",
            IsBuiltIn = true,
            Settings = new FilePrintSettings
            {
                PaperSize = "A4", Duplex = DuplexMode.OneSided, Color = ColorMode.BlackWhite,
                Quality = PrintQualityMode.Standard, PagesPerSheet = 1,
            },
        },
        new PrintTemplate
        {
            Name = "双面省纸",
            Description = "A4、双面长边、黑白、每张纸 2 页、草稿或标准质量",
            IsBuiltIn = true,
            Settings = new FilePrintSettings
            {
                PaperSize = "A4", Duplex = DuplexMode.TwoSidedLongEdge, Color = ColorMode.BlackWhite,
                PagesPerSheet = 2, Quality = PrintQualityMode.Standard,
            },
        },
        new PrintTemplate
        {
            Name = "合同打印",
            Description = "A4、单面、黑白、实际大小、每个文件独立任务",
            IsBuiltIn = true,
            Settings = new FilePrintSettings
            {
                PaperSize = "A4", Duplex = DuplexMode.OneSided, Color = ColorMode.BlackWhite,
                ScaleMode = ScaleMode.ActualSize, ForceIndependentJob = true,
            },
        },
        new PrintTemplate
        {
            Name = "课件讲义",
            Description = "A4、横向、黑白、每张纸 4 页、双面长边",
            IsBuiltIn = true,
            TargetDocumentType = DocumentType.PowerPoint,
            Settings = new FilePrintSettings
            {
                PaperSize = "A4", Orientation = OrientationMode.Landscape, Color = ColorMode.BlackWhite,
                PagesPerSheet = 4, Duplex = DuplexMode.TwoSidedLongEdge,
            },
        },
        new PrintTemplate
        {
            Name = "彩色图片",
            Description = "照片打印机、彩色、高质量、照片纸、无边距",
            IsBuiltIn = true,
            TargetDocumentType = DocumentType.Image,
            Settings = new FilePrintSettings
            {
                Color = ColorMode.Color, Quality = PrintQualityMode.High,
                MediaType = "照片纸", ScaleMode = ScaleMode.FillPaper,
            },
        },
        new PrintTemplate
        {
            Name = "Excel 报表",
            Description = "A4、横向、一页宽、自动分页、重复标题行",
            IsBuiltIn = true,
            TargetDocumentType = DocumentType.Excel,
            Settings = new FilePrintSettings
            {
                PaperSize = "A4", Orientation = OrientationMode.Landscape,
                Excel = { FitToPageWidth = true, AutoPageBreak = true, RepeatHeaderRows = true },
            },
        },
    };

    /// <summary>规则匹配（PRD 23.3 智能应用模板）</summary>
    public static PrintTemplate? Match(PrintFileItem item, IReadOnlyList<PrintTemplate> templates)
    {
        return templates
            .Where(t => !t.IsBuiltIn || t.TargetDocumentType == null || t.TargetDocumentType == item.DocumentType)
            .Where(t => t.MatchRule != null || t.TargetDocumentType != null)
            .OrderByDescending(t => t.Priority)
            .FirstOrDefault(t => Matches(t, item));
    }

    private static bool Matches(PrintTemplate t, PrintFileItem item)
    {
        if (t.TargetDocumentType != null && t.TargetDocumentType != item.DocumentType) return false;
        if (t.TargetPrinter != null && !string.IsNullOrEmpty(t.Settings.PrinterName) &&
            !t.Settings.PrinterName.Equals(item.Settings.PrinterName, StringComparison.OrdinalIgnoreCase)) return false;
        if (!string.IsNullOrEmpty(t.MatchRule))
        {
            var rule = t.MatchRule;
            var name = Path.GetFileNameWithoutExtension(item.FilePath);
            if (rule.Contains("包含") && name.Contains(rule.Replace("包含", "").Trim('"'))) return true;
            if (rule.StartsWith("类型=") && item.DocumentType.ToString().Equals(rule[3..], StringComparison.OrdinalIgnoreCase)) return true;
            if (rule.Equals("*", StringComparison.Ordinal)) return true;
            return false;
        }
        return t.TargetDocumentType != null;
    }
}
