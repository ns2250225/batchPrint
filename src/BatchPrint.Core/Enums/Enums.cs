using System.ComponentModel;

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
    [Description("默认")]
    Default = 0,
    [Description("单面")]
    OneSided = 1,
    [Description("双面（长边翻转）")]
    TwoSidedLongEdge = 2,
    [Description("双面（短边翻转）")]
    TwoSidedShortEdge = 3,
}

/// <summary>彩色模式（PRD 15.4）</summary>
public enum ColorMode
{
    [Description("默认")]
    Default = 0,
    [Description("彩色")]
    Color = 1,
    [Description("灰度")]
    Grayscale = 2,
    [Description("黑白")]
    BlackWhite = 3,
    [Description("自动")]
    Auto = 4,
}

/// <summary>页面方向（PRD 15.6）</summary>
public enum OrientationMode
{
    [Description("自动")]
    Auto = 0,
    [Description("纵向")]
    Portrait = 1,
    [Description("横向")]
    Landscape = 2,
    [Description("保持原方向")]
    KeepOriginal = 3,
    [Description("逐页判断")]
    PerPage = 4,
}

/// <summary>缩放方式（PRD 15.7）</summary>
public enum ScaleMode
{
    [Description("实际大小")]
    ActualSize = 0,
    [Description("适合可打印区域")]
    FitToPrintableArea = 1,
    [Description("适合纸张")]
    FitToPaper = 2,
    [Description("充满纸张")]
    FillPaper = 3,
    [Description("超大缩至可打印")]
    ShrinkOversized = 4,
    [Description("自定义")]
    Custom = 5,
    [Description("自动旋转并居中")]
    AutoRotateAndCenter = 6,
}

/// <summary>打印质量（PRD 15.11）</summary>
public enum PrintQualityMode
{
    [Description("默认")]
    Default = 0,
    [Description("草稿")]
    Draft = 1,
    [Description("标准")]
    Standard = 2,
    [Description("高质量")]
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
    [Description("严格按文件顺序")]
    StrictFileOrder = 0,
    [Description("按打印机并行")]
    ParallelByPrinter = 1,
    [Description("按打印机顺序")]
    SequentialByPrinter = 2,
    [Description("按优先级")]
    ByPriority = 3,
    [Description("小任务优先")]
    SmallJobFirst = 4,
    [Description("大任务优先")]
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
    [Description("自动")]
    Auto = 0,
    [Description("优先 Office")]
    PreferOffice = 1,
    [Description("优先 LibreOffice")]
    PreferLibreOffice = 2,
    [Description("仅 Office")]
    OnlyOffice = 3,
    [Description("仅 LibreOffice")]
    OnlyLibreOffice = 4,
    [Description("每次询问")]
    AskEachTime = 5,
    [Description("优先 WPS")]
    PreferWps = 6,
    [Description("仅 WPS")]
    OnlyWps = 7,
}

/// <summary>转换引擎</summary>
public enum ConversionEngine
{
    None = 0,
    MicrosoftOffice = 1,
    LibreOffice = 2,
    BuiltIn = 3, // 应用内直接解析（图片、TXT、CSV）
    Wps = 4,     // WPS Office（COM，Worker 子进程隔离）
}

/// <summary>PDF 打印模式（PRD 17.2）</summary>
public enum PdfPrintMode
{
    [Description("自动")]
    Auto = 0,
    [Description("优先矢量")]
    VectorPreferred = 1,
    [Description("兼容模式")]
    Compatible = 2,
    [Description("始终栅格化")]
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
    [Description("纯文本")]
    PlainText = 0,
    [Description("Markdown")]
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
