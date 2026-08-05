using BatchPrint.Core.Enums;
using BatchPrint.Core.Models;

namespace BatchPrint.Core.Utils;

/// <summary>文件格式识别（PRD 7 / 12.3）</summary>
public static class FileFormatDetector
{
    private static readonly HashSet<string> PdfExt = new(StringComparer.OrdinalIgnoreCase) { ".pdf" };
    private static readonly HashSet<string> WordExt = new(StringComparer.OrdinalIgnoreCase) { ".doc", ".docx", ".rtf", ".docm", ".dot", ".dotx", ".odt" };
    private static readonly HashSet<string> ExcelExt = new(StringComparer.OrdinalIgnoreCase) { ".xls", ".xlsx", ".xlsm", ".xlsb", ".csv", ".ods" };
    private static readonly HashSet<string> PptExt = new(StringComparer.OrdinalIgnoreCase) { ".ppt", ".pptx", ".pps", ".ppsx", ".pptm", ".ppsm", ".odp" };
    private static readonly HashSet<string> ImageExt = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp", ".bmp", ".gif", ".tif", ".tiff", ".heic", ".jfif",
    };
    private static readonly HashSet<string> TextExt = new(StringComparer.OrdinalIgnoreCase) { ".txt", ".log", ".md" };

    public static bool IsSupportedExtension(string path)
    {
        var ext = Path.GetExtension(path);
        return PdfExt.Contains(ext) || WordExt.Contains(ext) || ExcelExt.Contains(ext) ||
               PptExt.Contains(ext) || ImageExt.Contains(ext) || TextExt.Contains(ext);
    }

    public static DocumentType Detect(string path)
    {
        var ext = Path.GetExtension(path);
        if (PdfExt.Contains(ext)) return DocumentType.Pdf;
        if (WordExt.Contains(ext)) return DocumentType.Word;
        if (ExcelExt.Contains(ext)) return DocumentType.Excel;
        if (PptExt.Contains(ext)) return DocumentType.PowerPoint;
        if (ImageExt.Contains(ext)) return DocumentType.Image;
        if (TextExt.Contains(ext)) return DocumentType.Text;
        return DocumentType.Unknown;
    }

    /// <summary>文件校验（PRD 12.3）</summary>
    public static IReadOnlyList<string> Validate(string path, AppSettings? settings = null)
    {
        var errors = new List<string>();
        if (!File.Exists(path)) { errors.Add("文件不存在"); return errors; }
        if (Path.GetFileName(path).StartsWith('~') || Path.GetFileName(path).StartsWith('$'))
        { errors.Add("临时文件或 Office 锁文件"); return errors; }

        var fi = new FileInfo(path);
        if (fi.Length == 0) errors.Add("文件为空");
        if (settings != null && fi.Length > settings.MaxFileSizeBytes) errors.Add("文件大小超过限制");
        if (path.Length > 260 && !path.StartsWith(@"\\?\")) errors.Add("文件路径过长");

        var type = Detect(path);
        if (type == DocumentType.Unknown) errors.Add("不支持的格式");
        return errors;
    }

    public static bool ContainsMacro(string path)
    {
        var ext = Path.GetExtension(path);
        return ext.Equals(".docm", StringComparison.OrdinalIgnoreCase) ||
               ext.Equals(".xlsm", StringComparison.OrdinalIgnoreCase) ||
               ext.Equals(".pptm", StringComparison.OrdinalIgnoreCase) ||
               ext.Equals(".ppsm", StringComparison.OrdinalIgnoreCase);
    }
}
