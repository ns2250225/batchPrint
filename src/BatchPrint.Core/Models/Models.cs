using BatchPrint.Core.Enums;

namespace BatchPrint.Core.Models;

/// <summary>打印警告</summary>
public sealed class PrintWarning
{
    public string Code { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public WarningLevel Level { get; set; } = WarningLevel.Warning;
    public bool IsError => Level == WarningLevel.Error;
}

public enum WarningLevel
{
    Info = 0,
    Warning = 1,
    Error = 2,
}

/// <summary>文件项（PRD §29 PrintFileItem）</summary>
public sealed class PrintFileItem : System.ComponentModel.INotifyPropertyChanged
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string FilePath { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public DocumentType DocumentType { get; set; } = DocumentType.Unknown;
    public long FileSize { get; set; }
    public string? FileHash { get; set; }
    public DateTimeOffset FileModifiedTime { get; set; }
    public int? OriginalPageCount { get; set; }
    public int? OutputPageCount { get; set; }
    public int Order { get; set; }
    public Guid? GroupId { get; set; }
    public FilePrintSettings Settings { get; set; } = new();
    public List<PrintWarning> Warnings { get; set; } = new();
    public ConversionEngine ConversionEngine { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string? Password { get; set; }                 // PDF 密码（仅内存，不持久化）

    private FileProcessStatus _processStatus = FileProcessStatus.WaitingParse;
    public FileProcessStatus ProcessStatus
    {
        get => _processStatus;
        set
        {
            if (_processStatus == value) return;
            _processStatus = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(StatusLabel));
        }
    }

    private PrintExecutionStatus _printStatus = PrintExecutionStatus.NotPrinted;
    public PrintExecutionStatus PrintStatus
    {
        get => _printStatus;
        set
        {
            if (_printStatus == value) return;
            _printStatus = value;
            OnPropertyChanged();
        }
    }

    private string? _convertedPdfPath;
    public string? ConvertedPdfPath
    {
        get => _convertedPdfPath;
        set
        {
            if (_convertedPdfPath == value) return;
            _convertedPdfPath = value;
            OnPropertyChanged();
        }
    }

    private bool _isEnabled = true;
    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            if (_isEnabled == value) return;
            _isEnabled = value;
            OnPropertyChanged();
        }
    }

    private string? _errorMessage;
    public string? ErrorMessage
    {
        get => _errorMessage;
        set
        {
            if (_errorMessage == value) return;
            _errorMessage = value;
            OnPropertyChanged();
        }
    }

    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([System.Runtime.CompilerServices.CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(name));

    public string TypeLabel => DocumentType switch
    {
        DocumentType.Pdf => "PDF",
        DocumentType.Word => "Word",
        DocumentType.Excel => "Excel",
        DocumentType.PowerPoint => "PowerPoint",
        DocumentType.Image => "图片",
        DocumentType.Text => "TXT",
        _ => "未知",
    };

    public string SizeLabel => FileSize >= 1 << 30
        ? $"{FileSize / (double)(1 << 30):F1} GB"
        : FileSize >= 1 << 20
            ? $"{FileSize / (double)(1 << 20):F0} MB"
            : $"{FileSize / (double)(1 << 10):F0} KB";

    public string StatusLabel => ProcessStatus switch
    {
        FileProcessStatus.WaitingParse => "等待解析",
        FileProcessStatus.Parsing => "解析中",
        FileProcessStatus.WaitingConvert => "等待转换",
        FileProcessStatus.Converting => "转换中",
        FileProcessStatus.GeneratingPreview => "生成预览",
        FileProcessStatus.Ready => "可以打印",
        FileProcessStatus.HasWarning => "存在警告",
        FileProcessStatus.ConvertFailed => "转换失败",
        FileProcessStatus.SourceMissing => "源文件丢失",
        FileProcessStatus.Disabled => "已禁用",
        _ => "未知",
    };

    public string Extension => Path.GetExtension(FilePath);
}

/// <summary>文件分组（PRD 13.2）</summary>
public sealed class PrintGroup
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public int Order { get; set; }
    public string? PrinterName { get; set; }       // 组独立打印机
    public string? TemplateName { get; set; }      // 组独立模板
    public int Priority { get; set; }
    public bool IsEnabled { get; set; } = true;
    public bool EnableSeparatorPage { get; set; }
    public bool PauseAfterGroup { get; set; }      // 分组完成后暂停
    public string? PauseMessage { get; set; }      // 分组完成后提醒换纸
}

/// <summary>批量打印项目（PRD §29 BatchPrintProject）</summary>
public sealed class BatchPrintProject
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public List<PrintFileItem> Files { get; set; } = new();
    public List<PrintGroup> Groups { get; set; } = new();
    public List<PlannedPrintJob> PlannedJobs { get; set; } = new();
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.Now;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.Now;
    public BatchProjectStatus Status { get; set; } = BatchProjectStatus.Draft;
    public PrintOrderMode OrderMode { get; set; } = PrintOrderMode.ParallelByPrinter;
    public string? SavedPath { get; set; }
    public int TotalOriginalPages => Files.Sum(f => f.OriginalPageCount ?? 0);
    public int TotalOutputPages => Files.Sum(f => f.OutputPageCount ?? 0);

    public void ReorderBy(List<Guid> orderedIds)
    {
        Files = orderedIds
            .Select((id, i) => (id, i))
            .Join(Files, x => x.id, f => f.Id, (x, f) => (f, x.i))
            .OrderBy(x => x.i)
            .Select(x => x.f)
            .ToList();
        for (var i = 0; i < Files.Count; i++) Files[i].Order = i;
        UpdatedAt = DateTimeOffset.Now;
    }
}

/// <summary>规划后的系统打印任务（PRD §29 PlannedPrintJob）</summary>
public sealed class PlannedPrintJob
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string PrinterName { get; set; } = string.Empty;
    public List<Guid> FileIds { get; set; } = new();
    public ValidatedPrintTicket Ticket { get; set; } = new();
    public int EstimatedPages { get; set; }
    public int EstimatedSheets { get; set; }
    public int Priority { get; set; }
    public int? WindowsJobId { get; set; }
    public PrintJobStatus Status { get; set; } = PrintJobStatus.WaitingPlan;
    public DateTimeOffset? SubmittedAt { get; set; }
    public string? ErrorMessage { get; set; }
    public PausePointKind PauseAfter { get; set; } = PausePointKind.None;
    public string? PauseMessage { get; set; }
    public int RetryCount { get; set; }
    public int SubmittedPages { get; set; }   // 已提交页数（用于状态展示）
}

/// <summary>验证后的 PrintTicket 结果（PRD 19.1）</summary>
public sealed class ValidatedPrintTicket
{
    public bool IsValid { get; set; } = true;
    public List<string> AdjustedParameters { get; set; } = new();   // 被降级的参数说明
    public List<string> ConflictingParameters { get; set; } = new();
    public string? TicketXml { get; set; }
    public string PaperSize { get; set; } = "A4";
    public DuplexMode Duplex { get; set; } = DuplexMode.Default;
    public ColorMode Color { get; set; } = ColorMode.Default;
    public OrientationMode Orientation { get; set; } = OrientationMode.Auto;
    public int Copies { get; set; } = 1;
    public bool Collate { get; set; } = true;
    public string? PaperSource { get; set; }
    public string? MediaType { get; set; }
    public int? Dpi { get; set; }
    public PrintQualityMode Quality { get; set; } = PrintQualityMode.Default;

    public string GetDriverParameterKey()
    {
        return string.Join("|", new[]
        {
            PaperSize,
            PaperSource ?? string.Empty,
            Duplex.ToString(),
            Color.ToString(),
            Quality.ToString(),
            Dpi?.ToString() ?? string.Empty,
            MediaType ?? string.Empty,
        });
    }
}
