using BatchPrint.Core.Enums;

namespace BatchPrint.Core.Models;

/// <summary>文件类型专属打印参数：Excel（PRD 7.3）</summary>
public sealed class ExcelPrintSettings
{
    public ExcelPrintScope PrintScope { get; set; } = ExcelPrintScope.AllVisibleSheets;
    public string? SheetName { get; set; }
    public string? PrintArea { get; set; }
    public bool FitToPageWidth { get; set; } = true;   // 一页宽
    public bool FitToPageHeight { get; set; }
    public bool FitToSinglePage { get; set; }          // 缩放到单页
    public bool PrintGridLines { get; set; }
    public bool PrintHeadings { get; set; }            // 行列标题
    public bool RepeatHeaderRows { get; set; }         // 重复标题行
    public bool RepeatHeaderColumns { get; set; }      // 重复标题列
    public bool PrintFormulas { get; set; }
    public bool PrintNotes { get; set; }
    public bool AutoPageBreak { get; set; } = true;
}

/// <summary>文件类型专属打印参数：PowerPoint（PRD 7.4）</summary>
public sealed class PowerPointPrintSettings
{
    public SlideHandoutMode HandoutMode { get; set; } = SlideHandoutMode.OnePerPage;
    public bool IncludeHiddenSlides { get; set; }
    public bool DrawSlideFrame { get; set; }           // 幻灯片边框
    public bool Grayscale { get; set; }
    public bool PureBlackWhite { get; set; }
    public bool HighQualityImages { get; set; } = true;
    public bool FrameSlides { get; set; }
}

/// <summary>文件类型专属打印参数：图片（PRD 7.5）</summary>
public sealed class ImagePrintSettings
{
    public ImageImpositionMode ImpositionMode { get; set; } = ImageImpositionMode.OnePerPage;
    public int Columns { get; set; } = 2;              // 多图拼版列数
    public int Rows { get; set; } = 2;                 // 多图拼版行数
    public ImageFitMode FitMode { get; set; } = ImageFitMode.FitProportional;
    public double Rotation { get; set; }               // 角度
    public bool AddBorder { get; set; }
    public bool PrintFileName { get; set; }
    public bool PrintDateTime { get; set; }
    public bool Grayscale { get; set; }
    public bool BlackWhite { get; set; }               // 二值化
    public int Dpi { get; set; } = 300;
    // 证件照排版
    public double IdPhotoWidthMm { get; set; } = 35;
    public double IdPhotoHeightMm { get; set; } = 45;
    // 联系表
    public int ContactSheetColumns { get; set; } = 4;
    public int ContactSheetRows { get; set; } = 4;
}

/// <summary>文件类型专属打印参数：TXT（PRD 7.6）</summary>
public sealed class TextPrintSettings
{
    public string FontFamily { get; set; } = "Microsoft YaHei";
    public double FontSize { get; set; } = 10.5;
    public double LineSpacing { get; set; } = 1.2;
    public double MarginMm { get; set; } = 15;
    public bool WordWrap { get; set; } = true;
    public bool LineNumbers { get; set; }
    public bool HeaderFooter { get; set; } = true;
    public bool ShowFileNameTitle { get; set; } = true;
    public int TabWidth { get; set; } = 4;
    public TextRenderMode RenderMode { get; set; } = TextRenderMode.PlainText;
    public string Encoding { get; set; } = "UTF-8";
}

/// <summary>每个文件的完整打印参数（PRD §29 FilePrintSettings）</summary>
public sealed class FilePrintSettings
{
    public string PrinterName { get; set; } = string.Empty;
    public int Copies { get; set; } = 1;
    public bool Collate { get; set; } = true;
    public string PageRange { get; set; } = "all";
    public PageRangeKind PageRangeKind { get; set; } = PageRangeKind.All;
    public DuplexMode Duplex { get; set; } = DuplexMode.Default;
    public ColorMode Color { get; set; } = ColorMode.Default;
    public string PaperSize { get; set; } = "A4";
    public string? PaperSource { get; set; }
    public OrientationMode Orientation { get; set; } = OrientationMode.Auto;
    public ScaleMode ScaleMode { get; set; } = ScaleMode.FitToPrintableArea;
    public double CustomScale { get; set; } = 100;
    public int PagesPerSheet { get; set; } = 1;
    public PagesPerSheetOrder PagesPerSheetOrder { get; set; } = PagesPerSheetOrder.LeftToRight;
    public double PagesPerSheetSpacing { get; set; } = 0;      // 页面间距（像素）
    public bool PagesPerSheetBorder { get; set; } = true;       // 页面边框
    public bool PageNumberLabels { get; set; }
    public PrintQualityMode Quality { get; set; } = PrintQualityMode.Default;
    public int? Dpi { get; set; }
    public string? MediaType { get; set; }
    public bool ForceIndependentJob { get; set; }
    public bool StartOnNewSheet { get; set; }
    public FileStartRule StartRule { get; set; } = FileStartRule.FollowPrevious;
    public bool EnableSeparatorPage { get; set; }              // 文件分隔页
    public string? SeparatorPageText { get; set; }
    public string? HeaderText { get; set; }                    // 页眉
    public string? FooterText { get; set; }                    // 页脚
    public bool WatermarkEnabled { get; set; }
    public string? WatermarkText { get; set; }
    public bool ManualDuplex { get; set; }                     // 手动双面（先奇数后偶数）
    public bool PrintPageRotation { get; set; } = true;        // 自动旋转并居中
    public int? RotationDegrees { get; set; }                  // 整档旋转
    public bool ApplyGrayscaleFilter { get; set; }             // 应用层灰度
    public bool ApplyBlackWhiteFilter { get; set; }            // 应用层二值化
    public string? AdvancedDriverSettingsRef { get; set; }     // 高级驱动配置引用（仅打开驱动属性窗口）

    public ExcelPrintSettings Excel { get; set; } = new();
    public PowerPointPrintSettings PowerPoint { get; set; } = new();
    public ImagePrintSettings Image { get; set; } = new();
    public TextPrintSettings Text { get; set; } = new();

    public FilePrintSettings Clone()
    {
        var json = System.Text.Json.JsonSerializer.Serialize(this);
        return System.Text.Json.JsonSerializer.Deserialize<FilePrintSettings>(json)!;
    }

    /// <summary>用于任务规划合并判断的“驱动级参数键”（PRD 18.1）</summary>
    public string GetDriverParameterKey()
    {
        return string.Join("|", new[]
        {
            PrinterName,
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
