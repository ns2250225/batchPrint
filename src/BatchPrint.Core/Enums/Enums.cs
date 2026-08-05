namespace BatchPrint.Core.Enums;

/// <summary>文档类型</summary>
public enum DocumentType
{
    Unknown = 0,
    Pdf = 1,
    Word = 2,
    Excel = 3,
    PowerPoint = 4,
    Image = 5,
    Text = 6,
}

/// <summary>文件处理状态（PRD 30.1）</summary>
public enum FileProcessStatus
{
    WaitingParse = 0,
    Parsing = 1,
    WaitingConvert = 2,
    Converting = 3,
    GeneratingPreview = 4,
    Ready = 5,
    HasWarning = 6,
    ConvertFailed = 7,
    SourceMissing = 8,
    Disabled = 9,
}

/// <summary>文件打印执行状态</summary>
public enum PrintExecutionStatus
{
    NotPrinted = 0,
    Planned = 1,
    Submitted = 2,
    Printing = 3,
    Paused = 4,
    NeedsUserAction = 5,
    Completed = 6,
    Failed = 7,
    Cancelled = 8,
    Unknown = 9,
}

/// <summary>批量任务状态（PRD 30.3）</summary>
public enum BatchProjectStatus
{
    Draft = 0,
    Preparing = 1,
    HasWarning = 2,
    HasError = 3,
    ReadyToPrint = 4,
    Printing = 5,
    PartiallyCompleted = 6,
    AllCompleted = 7,
    Cancelled = 8,
}

/// <summary>系统打印任务状态（PRD 30.2）</summary>
public enum PrintJobStatus
{
    WaitingPlan = 0,
    Validating = 1,
    WaitingSubmit = 2,
    Submitting = 3,
    Submitted = 4,
    Printing = 5,
    Paused = 6,
    NeedsUserAction = 7,
    QueueCompleted = 8,
    Failed = 9,
    Cancelled = 10,
    Unknown = 11,
}

/// <summary>单双面模式（PRD 15.3）</summary>
public enum DuplexMode
{
    Default = 0,
    OneSided = 1,
    TwoSidedLongEdge = 2,
    TwoSidedShortEdge = 3,
}

/// <summary>彩色模式（PRD 15.4）</summary>
public enum ColorMode
{
    Default = 0,
    Color = 1,
    Grayscale = 2,
    BlackWhite = 3,
    Auto = 4,
}

/// <summary>页面方向（PRD 15.6）</summary>
public enum OrientationMode
{
    Auto = 0,
    Portrait = 1,
    Landscape = 2,
    KeepOriginal = 3,
    PerPage = 4,
}

/// <summary>缩放方式（PRD 15.7）</summary>
public enum ScaleMode
{
    ActualSize = 0,
    FitToPrintableArea = 1,
    FitToPaper = 2,
    FillPaper = 3,
    ShrinkOversized = 4,
    Custom = 5,
    AutoRotateAndCenter = 6,
}

/// <summary>打印质量（PRD 15.11）</summary>
public enum PrintQualityMode
{
    Default = 0,
    Draft = 1,
    Standard = 2,
    High = 3,
}

/// <summary>页码范围类型</summary>
public enum PageRangeKind
{
    All = 0,
    Current = 1,
    Custom = 2,
    Odd = 3,
    Even = 4,
    Reverse = 5,
    Selected = 6,
}

/// <summary>文件起始规则（PRD 18.4）</summary>
public enum FileStartRule
{
    FollowPrevious = 0,
    NewPage = 1,
    NewSheetFront = 2,
    AlwaysIndependentJob = 3,
}

/// <summary>打印顺序（PRD 20.3）</summary>
public enum PrintOrderMode
{
    StrictFileOrder = 0,
    ParallelByPrinter = 1,
    SequentialByPrinter = 2,
    ByPriority = 3,
    SmallJobFirst = 4,
    LargeJobFirst = 5,
}

/// <summary>暂停点位置（PRD 20.4）</summary>
public enum PausePointKind
{
    None = 0,
    AfterFile = 1,
    AfterGroup = 2,
    BeforePaperChange = 3,
    BeforeTrayChange = 4,
    BeforeMediaChange = 5,
}

/// <summary>Office 转换模式（PRD 16.3）</summary>
public enum ConversionMode
{
    Auto = 0,
    PreferOffice = 1,
    PreferLibreOffice = 2,
    OnlyOffice = 3,
    OnlyLibreOffice = 4,
    AskEachTime = 5,
}

/// <summary>转换引擎</summary>
public enum ConversionEngine
{
    None = 0,
    MicrosoftOffice = 1,
    LibreOffice = 2,
    BuiltIn = 3, // 应用内直接解析（图片、TXT、CSV）
}

/// <summary>PDF 打印模式（PRD 17.2）</summary>
public enum PdfPrintMode
{
    Auto = 0,
    VectorPreferred = 1,
    Compatible = 2,
    AlwaysRasterize = 3,
}

/// <summary>每张纸页数排列方向</summary>
public enum PagesPerSheetOrder
{
    LeftToRight = 0,
    RightToLeft = 1,
    TopToBottom = 2,
}

/// <summary>图片适应模式</summary>
public enum ImageFitMode
{
    FitProportional = 0,
    FillCrop = 1,
    ActualSize = 2,
}

/// <summary>图片拼版模式（PRD 7.5）</summary>
public enum ImageImpositionMode
{
    OnePerPage = 0,
    Multiple = 1,
    IdPhoto = 2,
    ContactSheet = 3,
}

/// <summary>TXT 渲染模式</summary>
public enum TextRenderMode
{
    PlainText = 0,
    Markdown = 1,
}

/// <summary>Excel 工作表打印范围</summary>
public enum ExcelPrintScope
{
    AllVisibleSheets = 0,
    ActiveSheet = 1,
    SelectedSheets = 2,
}

/// <summary>PowerPoint 讲义版式（PRD 7.4）</summary>
public enum SlideHandoutMode
{
    OnePerPage = 0,
    TwoPerPage = 1,
    ThreePerPage = 2,
    FourPerPage = 3,
    SixPerPage = 4,
    NinePerPage = 5,
    NotesPage = 6,
    Outline = 7,
}

/// <summary>打印机状态（PRD 14.2）</summary>
public enum PrinterStatus
{
    Ready = 0,
    Offline = 1,
    Paused = 2,
    Printing = 3,
    OutOfPaper = 4,
    PaperJam = 5,
    TrayEmpty = 6,
    TonerLow = 7,
    InkLow = 8,
    CoverOpen = 9,
    NeedsUserAction = 10,
    Error = 11,
    Unknown = 12,
}

/// <summary>任务规划时文件合并/拆分所需的能力枚举</summary>
public enum MediaType
{
    None = 0,
    Plain = 1,
    Thick = 2,
    Thin = 3,
    Photo = 4,
    Glossy = 5,
    Envelope = 6,
    Label = 7,
    Recycled = 8,
    Cardstock = 9,
}
