using BatchPrint.Core.Enums;
using BatchPrint.Core.Models;

namespace BatchPrint.Core.Services;

/// <summary>文档转换服务（PRD 28.2 / 16）</summary>
public interface IDocumentConversionService
{
    /// <summary>转换文件为可打印 PDF（Office→PDF；图片/TXT→PDF 或直接渲染页），返回转换结果</summary>
    Task<ConversionResult> ConvertToPrintableAsync(PrintFileItem item, CancellationToken ct = default);

    /// <summary>解析文档基本信息（页数、加密状态等）</summary>
    Task<ParseResult> ParseAsync(PrintFileItem item, CancellationToken ct = default);
}

public sealed class ConversionResult
{
    public bool Success { get; set; }
    public string? PdfPath { get; set; }
    public int PageCount { get; set; }
    public ConversionEngine Engine { get; set; } = ConversionEngine.None;
    public string? Error { get; set; }
    public bool RequiresPassword { get; set; }
    public IReadOnlyList<PrintWarning> Warnings { get; set; } = Array.Empty<PrintWarning>();
}

public sealed class ParseResult
{
    public bool Success { get; set; }
    public int? PageCount { get; set; }
    public bool IsEncrypted { get; set; }
    public string? Error { get; set; }
    public IReadOnlyList<PrintWarning> Warnings { get; set; } = Array.Empty<PrintWarning>();
}

/// <summary>PDF 渲染服务（PRD 28.3 / 17）</summary>
public interface IPdfRenderService
{
    /// <summary>打开 PDF（支持密码）</summary>
    IDisposable Open(string path, string? password = null);

    /// <summary>页数</summary>
    int GetPageCount(IDisposable doc);

    /// <summary>渲染指定页为 PNG/JPEG 位图（缩略图/预览/栅格化打印）</summary>
    byte[] RenderPage(IDisposable doc, int pageIndex, double scale, PdfRenderFormat format = PdfRenderFormat.Png);

    /// <summary>渲染指定页到 Stream（内存友好的按需加载）</summary>
    void RenderPageToStream(IDisposable doc, int pageIndex, double scale, Stream output, PdfRenderFormat format = PdfRenderFormat.Png);

    /// <summary>读取页面尺寸（点，1/72 英寸）</summary>
    (double Width, double Height) GetPageSize(IDisposable doc, int pageIndex);
}

public enum PdfRenderFormat
{
    Png,
    Jpeg,
    Bmp,
}

/// <summary>打印规划服务（PRD 28.6 / 18）</summary>
public interface IPrintPlanningService
{
    /// <summary>根据每个文件的参数规划系统打印任务（合并/拆分）</summary>
    IReadOnlyList<PlannedPrintJob> Plan(BatchPrintProject project);

    /// <summary>计算打印前检查摘要（PRD 20.1）</summary>
    PrintCheckSummary BuildCheckSummary(BatchPrintProject project, IReadOnlyList<PlannedPrintJob> jobs);
}

/// <summary>参数模板服务（PRD 23）</summary>
public interface ITemplateService
{
    IReadOnlyList<PrintTemplate> GetTemplates();
    IReadOnlyList<PrintTemplate> GetBuiltInTemplates();
    void Save(PrintTemplate template);
    void Delete(Guid id);
    /// <summary>智能应用模板（PRD 23.3）</summary>
    PrintTemplate? MatchTemplate(PrintFileItem item);
}

/// <summary>设置服务（PRD 25.1）</summary>
public interface ISettingsService
{
    AppSettings Get();
    void Save(AppSettings settings);
}

/// <summary>历史记录服务（PRD 24）</summary>
public interface IHistoryService
{
    void SaveProject(BatchPrintProject project);
    void MarkPrinted(BatchPrintProject project);
    IReadOnlyList<HistoryEntry> GetHistory(int limit = 50);
    BatchPrintProject? LoadProject(Guid projectId);
    void DeleteHistory(Guid projectId);
    void ClearHistory();
}

/// <summary>缓存与临时文件管理（PRD 25.2 / 25.3 / 26.3）</summary>
public interface ICacheService
{
    string DatabaseDirectory { get; }
    string CacheDirectory { get; }
    string TempDirectory { get; }
    string ThumbnailDirectory { get; }
    string ConvertedDirectory { get; }
    string LogDirectory { get; }
    string CrashReportDirectory { get; }
    string CreateTempFile(string extension, string? prefix = null);
    void CleanupTemp();
    void CleanupExpiredCache(int retentionDays);
    void CleanupExpiredLogs(int retentionDays);
    void ClearAll();
}
