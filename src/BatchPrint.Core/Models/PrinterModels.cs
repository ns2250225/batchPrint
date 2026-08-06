using BatchPrint.Core.Enums;

namespace BatchPrint.Core.Models;

/// <summary>打印机信息（PRD 14.1）</summary>
public sealed class PrinterInfo
{
    public string Name { get; set; } = string.Empty;
    public bool IsDefault { get; set; }
    public bool IsOffline { get; set; }
    public bool IsShared { get; set; }
    public string? DriverName { get; set; }
    public string? PortName { get; set; }
    public bool SupportsColor { get; set; }
    public bool SupportsDuplex { get; set; }
    public PrinterStatus Status { get; set; } = PrinterStatus.Unknown;
    public string StatusLabel { get; set; } = "状态未知";
    public bool IsAvailable => !IsOffline && Status != PrinterStatus.Error;
}

/// <summary>打印机能力（PRD 14.3）</summary>
public sealed class PrinterCapabilities
{
    public string PrinterName { get; set; } = string.Empty;
    public List<string> PaperSizes { get; set; } = new();
    public string DefaultPaperSize { get; set; } = "A4";
    public List<string> PaperSources { get; set; } = new();      // 纸盒
    public string? DefaultPaperSource { get; set; }
    public bool SupportsColor { get; set; }
    public bool SupportsDuplex { get; set; }
    public List<int> Resolutions { get; set; } = new();          // DPI
    public List<string> PrintQualities { get; set; } = new();
    public List<OrientationMode> SupportedOrientations { get; set; } = new() { OrientationMode.Portrait, OrientationMode.Landscape };
    public bool SupportsCollation { get; set; } = true;
    public List<int> SupportedPagesPerSheet { get; set; } = new() { 1, 2, 4, 6, 9, 16 };
    public bool SupportsBorderless { get; set; }
    public List<string> MediaTypes { get; set; } = new();
    public bool IsValid { get; set; } = true;
    public string? Error { get; set; }
}

/// <summary>队列中的打印任务信息（PRD 21.1）</summary>
public sealed class PrintJobInfo
{
    public int JobId { get; set; }
    public string JobName { get; set; } = string.Empty;
    public string PrinterName { get; set; } = string.Empty;
    public PrintJobStatus Status { get; set; } = PrintJobStatus.Unknown;
    public int TotalPages { get; set; }
    public int PagesPrinted { get; set; }
    public int Copies { get; set; } = 1;
    public DateTimeOffset? SubmittedAt { get; set; }
    public string? ErrorDescription { get; set; }
    public bool IsPaused { get; set; }
    public bool IsCancelled { get; set; }
    public bool IsCompleted { get; set; }
    public bool IsFailed { get; set; }
    public bool IsDeleted { get; set; }
    public bool IsSpooling { get; set; }
    public bool IsPrinting { get; set; }
    public bool IsOffline { get; set; }
    public bool IsOutOfPaper { get; set; }
    public bool IsPaperJam { get; set; }
    public bool IsTonerLow { get; set; }
    public string? DriverStatus { get; set; }
}

/// <summary>参数模板（PRD 23）</summary>
public sealed class PrintTemplate
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool IsBuiltIn { get; set; }
    public string? TargetPrinter { get; set; }
    public DocumentType? TargetDocumentType { get; set; }   // 文件类型模板
    public FilePrintSettings Settings { get; set; } = new();
    public string? MatchRule { get; set; }                  // 规则：如文件名包含"合同" / 类型为 PPTX
    public int Priority { get; set; }
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.Now;
}

/// <summary>应用设置（PRD 25.1）</summary>
public sealed class AppSettings
{
    public string DefaultPrinterName { get; set; } = string.Empty;
    public bool UseWindowsDefaultPrinter { get; set; } = true;
    public ConversionMode ConversionMode { get; set; } = ConversionMode.Auto;
    public PdfPrintMode PdfPrintMode { get; set; } = PdfPrintMode.Auto;
    public PrintOrderMode PrintOrderMode { get; set; } = PrintOrderMode.ParallelByPrinter;
    public int MaxConcurrentConversions { get; set; } = 2;
    public int MaxConcurrentPreviews { get; set; } = 4;
    public int MaxFilesPerBatch { get; set; } = 500;
    public long MaxFileSizeBytes { get; set; } = 2L << 30;
    public long MaxBatchTotalBytes { get; set; } = 20L << 30;
    public int MaxPagesPerFile { get; set; } = 10000;
    public int MaxPagesPerBatch { get; set; } = 50000;
    public bool AutoRetry { get; set; } = true;
    public List<int> AutoRetryDelaysSeconds { get; set; } = new() { 5, 15, 60 };
    public string Language { get; set; } = "zh-CN";
    public bool AutoCheckUpdate { get; set; }
    public int CacheRetentionDays { get; set; } = 7;
    public int LogRetentionDays { get; set; } = 30;
    public bool CleanTempOnExit { get; set; } = true;
    public bool ShowPrinterStateHint { get; set; } = true;
    public string? LibreOfficePath { get; set; }              // 手动指定的 LibreOffice 目录
    public bool UseBuiltInLibreOffice { get; set; }
    public string? PdfiumLibraryPath { get; set; }
}

/// <summary>环境检测结果（PRD 10.2 / 16.2）</summary>
public sealed class EnvironmentStatus
{
    public bool WordInstalled { get; set; }
    public bool ExcelInstalled { get; set; }
    public bool PowerPointInstalled { get; set; }
    public string? OfficeVersion { get; set; }
    public int OfficeBitness { get; set; }
    public bool WpsInstalled { get; set; }
    public string? WpsVersion { get; set; }
    public bool LibreOfficeInstalled { get; set; }
    public string? LibreOfficePath { get; set; }
    public string? LibreOfficeVersion { get; set; }
    public bool PdfiumReady { get; set; } = true;
    public bool PrintSpoolerRunning { get; set; }
    public int ConnectedPrinters { get; set; }
    public bool HeicExtensionAvailable { get; set; }

    public string WordLabel => WordInstalled ? "已安装" : "未安装";
    public string ExcelLabel => ExcelInstalled ? "已安装" : "未安装";
    public string PowerPointLabel => PowerPointInstalled ? "已安装" : "未安装";
    public string WpsLabel => WpsInstalled ? "已安装" : "未安装";
    public string LibreOfficeLabel => LibreOfficeInstalled ? "可用" : "不可用";
}

/// <summary>历史记录项（PRD 24.3）</summary>
public sealed class HistoryEntry
{
    public Guid ProjectId { get; init; }
    public string TaskName { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? PrintedAt { get; set; }
    public int FileCount { get; set; }
    public int PageCount { get; set; }
    public string Printers { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public int FailedCount { get; set; }
}

/// <summary>打印前检查摘要（PRD 20.1）</summary>
public sealed class PrintCheckSummary
{
    public string ProjectName { get; set; } = string.Empty;
    public int FileCount { get; set; }
    public int FinalPageCount { get; set; }
    public int JobCount { get; set; }
    public int PrinterCount { get; set; }
    public int EstimatedSheets { get; set; }
    public List<JobSummaryLine> Jobs { get; set; } = new();
    public int WarningCount { get; set; }
    public int ErrorCount { get; set; }
    public List<string> Warnings { get; set; } = new();
    public List<string> Errors { get; set; } = new();
    public bool CanPrint => ErrorCount == 0;
}

public sealed class JobSummaryLine
{
    public string PrinterName { get; set; } = string.Empty;
    public int Pages { get; set; }
    public string PaperSize { get; set; } = string.Empty;
    public string Mode { get; set; } = string.Empty;
}

/// <summary>暂停点（PRD 20.4）</summary>
public sealed class PausePoint
{
    public PausePointKind Kind { get; set; }
    public string Message { get; set; } = string.Empty;
    public int Order { get; set; }
}

/// <summary>打印渲染输出：每张纸一张位图（已应用缩放 / N-up / 滤镜）</summary>
public sealed class RenderedPage
{
    public required byte[] PngData { get; init; }
    public required double PageWidthMm { get; init; }
    public required double PageHeightMm { get; init; }
}

/// <summary>页面渲染器（把规划任务中的文件渲染为最终打印位图，PRD 17.2 栅格化路径）</summary>
public interface IPrintPageRenderer
{
    /// <summary>渲染任务的全部页面。files 已按顺序排列，忽略与 job 无关的文件。</summary>
    Task<IReadOnlyList<RenderedPage>> RenderForPrintAsync(
        PlannedPrintJob job,
        IReadOnlyList<PrintFileItem> files,
        double renderDpi = 300,
        CancellationToken ct = default);
}
