using BatchPrint.Core.Enums;
using BatchPrint.Core.Models;

namespace BatchPrint.Core.Services;

/// <summary>文件导入服务（PRD 28.1）</summary>
public interface IFileImportService
{
    /// <summary>导入文件列表，返回成功导入的文件项</summary>
    Task<IReadOnlyList<PrintFileItem>> ImportFilesAsync(IEnumerable<string> paths, bool includeSubFolders = false);

    /// <summary>导入文件夹</summary>
    Task<IReadOnlyList<PrintFileItem>> ImportFolderAsync(string folder, bool includeSubFolders = true, bool sortByName = true);

    /// <summary>重新校验文件（存在性、哈希变化）</summary>
    FileCheckResult CheckFile(PrintFileItem item);
}

public sealed class FileCheckResult
{
    public bool Exists { get; set; }
    public bool Changed { get; set; }
    public long? Size { get; set; }
    public DateTimeOffset? ModifiedTime { get; set; }
    public string? Hash { get; set; }
}

/// <summary>打印机发现服务（PRD 28.4）</summary>
public interface IPrinterDiscoveryService
{
    event EventHandler? PrintersChanged;
    IReadOnlyList<PrinterInfo> GetPrinters();
    PrinterInfo? GetDefaultPrinter();
    PrinterInfo? GetPrinter(string name);
    PrinterStatus GetStatus(string printerName);
    bool IsSpoolerRunning();
    Task RefreshAsync();
}

/// <summary>打印能力服务（PRD 28.5 / 19）</summary>
public interface IPrintCapabilityService
{
    PrinterCapabilities GetCapabilities(string printerName);
    /// <summary>生成并验证 PrintTicket，返回被调整的参数（PRD 19.1/19.2）</summary>
    ValidatedPrintTicket ValidateAndBuildTicket(string printerName, FilePrintSettings settings);
    /// <summary>打开打印机驱动高级属性窗口（PRD 14.5）</summary>
    void OpenPrinterPreferences(string printerName);
    void OpenDriverProperties(string printerName);
    void PrintTestPage(string printerName);
    void OpenPrintQueue(string printerName);
}

/// <summary>打印提交服务（PRD 28.7 / 20.2 静默打印）</summary>
public interface IPrintSubmissionService
{
    /// <summary>静默提交任务（不弹系统打印窗口），返回 Windows Job ID</summary>
    Task<int> SubmitAsync(PlannedPrintJob job, IReadOnlyList<PrintFileItem> files, CancellationToken ct = default);
}

/// <summary>打印队列监控服务（PRD 28.8 / 21）</summary>
public interface IPrintQueueMonitor
{
    event EventHandler<QueueChangedEventArgs>? QueueChanged;
    Task StartAsync(CancellationToken ct = default);
    Task<PrintJobInfo?> GetJobAsync(string printerName, int jobId);
    Task PauseAsync(string printerName, int jobId);
    Task ResumeAsync(string printerName, int jobId);
    Task CancelAsync(string printerName, int jobId);
    /// <summary>从打印队列中删除任务（JOB_CONTROL_DELETE，清除已完成/已取消/失败任务）</summary>
    Task DeleteAsync(string printerName, int jobId);
}

public sealed class QueueChangedEventArgs : EventArgs
{
    public required string PrinterName { get; init; }
    public required PrintJobInfo Job { get; init; }
}

/// <summary>环境检测服务（PRD 16.2 / 10.2）</summary>
public interface IEnvironmentService
{
    EnvironmentStatus Detect();
    /// <summary>尝试启动 Print Spooler 服务（可能需要管理员权限，PRD 32.3）</summary>
    bool TryStartSpooler();
}
