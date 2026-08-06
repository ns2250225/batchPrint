using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using BatchPrint.App.Services;
using BatchPrint.Core.Enums;
using BatchPrint.Core.Models;
using BatchPrint.Core.Services;
using BatchPrint.Core.Utils;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace BatchPrint.App.ViewModels;

/// <summary>批量打印工作台（PRD 11：文件列表 / 预览 / 参数 / 任务规划 / 一键打印）</summary>
public sealed partial class WorkspaceViewModel : ObservableObject
{
    private readonly IFileImportService _import;
    private readonly IDocumentConversionService _conversion;
    private readonly IPrinterDiscoveryService _discovery;
    private readonly IPrintCapabilityService _capability;
    private readonly IPrintPlanningService _planner;
    private readonly PrintSessionService _session;
    private readonly IHistoryService _history;
    private readonly ITemplateService _templates;
    private readonly ICacheService _cache;
    private readonly ILogger<WorkspaceViewModel> _logger;

    public ObservableCollection<PrintFileItem> Files { get; } = new();
    public ObservableCollection<PrinterInfo> Printers { get; } = new();
    public ObservableCollection<string> PaperSizes { get; } = new();
    public ObservableCollection<string> PaperSources { get; } = new();
    public ObservableCollection<string> MediaTypes { get; } = new();
    public ObservableCollection<int> DpiValues { get; } = new();

    [ObservableProperty]
    private PrintFileItem? _selectedFile;

    [ObservableProperty]
    private BitmapImage? _previewImage;

    [ObservableProperty]
    private string _previewPageLabel = "无预览";

    [ObservableProperty]
    private string _summaryLine = "0 个文件 | 原始 0 页 | 最终 0 页 | 0 台打印机";

    [ObservableProperty]
    private bool _isPrinting;

    [ObservableProperty]
    private string _printStatus = "就绪";

    [ObservableProperty]
    private string _projectName = "未命名任务";

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string _busyMessage = "";

    private int _previewIndex;

    private readonly SemaphoreSlim _convertGate = new(2, 2);
    private readonly object _previewLock = new();
    private int _previewGeneration;

    public WorkspaceViewModel(
        ILogger<WorkspaceViewModel> logger,
        IFileImportService import,
        IDocumentConversionService conversion,
        IPrinterDiscoveryService discovery,
        IPrintCapabilityService capability,
        IPrintPlanningService planner,
        PrintSessionService session,
        IHistoryService history,
        ITemplateService templates,
        ICacheService cache)
    {
        _logger = logger;
        _import = import;
        _conversion = conversion;
        _discovery = discovery;
        _capability = capability;
        _planner = planner;
        _session = session;
        _history = history;
        _templates = templates;
        _cache = cache;
        _session.ProgressChanged += OnPrintProgress;
    }

    public BatchPrintProject CurrentProject { get; } = new() { Name = "未命名任务" };

    public async Task InitializeAsync()
    {
        RefreshPrinters();
        if (SelectedFile == null && Files.Count > 0) SelectedFile = Files[0];
        UpdateSummary();
    }

    /// <summary>幂等刷新打印机列表（WorkspaceView 每次进入都会调用 InitializeAsync，必须 Clear 再填充）</summary>
    private void RefreshPrinters()
    {
        Printers.Clear();
        foreach (var p in _discovery.GetPrinters()) Printers.Add(p);
    }

    public void LoadFiles(IReadOnlyList<PrintFileItem> items)
    {
        Files.Clear();
        foreach (var item in items)
        {
            SubscribeFile(item);
            Files.Add(item);
        }
        CurrentProject.Files = Files.ToList();
        CurrentProject.UpdatedAt = DateTimeOffset.Now;
        if (Files.Count > 0) SelectedFile = Files[0];
        UpdateSummary();
        _ = Task.Run(async () => await ConvertAllPendingAsync(print: false));
    }

    /// <summary>订阅文件属性变化：转换/解析完成后自动刷新预览与列表状态</summary>
    private void SubscribeFile(PrintFileItem item)
    {
        item.PropertyChanged += OnFilePropertyChanged;
    }

    private void OnFilePropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (sender is not PrintFileItem f) return;
        if (e.PropertyName is nameof(PrintFileItem.ConvertedPdfPath) or nameof(PrintFileItem.ProcessStatus)
            && SelectedFile == f)
        {
            App.Current.Dispatcher.InvokeAsync(UpdatePreviewAsync);
        }
    }

    public void LoadProject(BatchPrintProject project)
    {
        Files.Clear();
        foreach (var f in project.Files) Files.Add(f);
        CurrentProject.Id = project.Id;        CurrentProject.Name = project.Name;
        ProjectName = project.Name;
        if (Files.Count > 0) SelectedFile = Files[0];
        UpdateSummary();
    }

    partial void OnSelectedFileChanged(PrintFileItem? value)
    {
        _previewIndex = 0;
        if (value == null)
        {
            PreviewImage = null;
            PreviewPageLabel = "无预览";
            return;
        }
        // 切换文件时刷新打印能力到该文件的打印机（PRD 14.3：纸张/纸盒/介质选项跟随打印机）
        OnSelectedPrinterChanged(value.Settings.PrinterName);
        UpdatePreviewAsync();
    }

    // ---------- 预览（PRD 11.2） ----------

    private async void UpdatePreviewAsync()
    {
        var file = SelectedFile;
        if (file == null) return;
        var generation = ++_previewGeneration;
        try
        {
            var pdfPath = file.DocumentType == DocumentType.Pdf ? file.FilePath : file.ConvertedPdfPath;
            if (string.IsNullOrEmpty(pdfPath) || !File.Exists(pdfPath))
            {
                // 等待转换/解析完成（完成后通过 PrintFileItem.PropertyChanged 事件驱动刷新预览）
                PreviewPageLabel = "等待转换后预览";
                return;
            }
            var pdfService = App.Services.GetService<IPdfRenderService>();
            if (pdfService == null) return;
            var png = await Task.Run(() =>
            {
                using var doc = pdfService.Open(pdfPath, file.Password);
                var pageCount = pdfService.GetPageCount(doc);
                var index = Math.Clamp(_previewIndex, 0, pageCount - 1);
                // 按预览区目标宽度渲染（约 900 像素），保证清晰度（PRD 11.2 预览质量）
                var (wPt, hPt) = pdfService.GetPageSize(doc, index);
                var scale = Math.Clamp(900.0 / Math.Max(1.0, wPt), 0.5, 2.5);
                return pdfService.RenderPage(doc, index, scale);
            });
            if (generation != _previewGeneration) return;
            var bmp = new BitmapImage();
            using var ms = new MemoryStream(png);
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.StreamSource = ms;
            bmp.EndInit();
            bmp.Freeze();
            PreviewImage = bmp;
            using var doc2 = pdfService.Open(pdfPath, file.Password);
            PreviewPageLabel = $"第 {_previewIndex + 1} / {pdfService.GetPageCount(doc2)} 页";
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "预览失败");
            PreviewPageLabel = "预览失败";
        }
    }

    [RelayCommand]
    private void PrevPage()
    {
        if (SelectedFile == null) return;
        if (_previewIndex > 0) { _previewIndex--; UpdatePreviewAsync(); }
    }

    [RelayCommand]
    private void NextPage()
    {
        if (SelectedFile == null) return;
        _previewIndex++;
        UpdatePreviewAsync();
    }

    // ---------- 文件操作（PRD 12 / 13） ----------

    [RelayCommand]
    private async Task AddFilesAsync()
    {
        var dlg = new OpenFileDialog
        {
            Title = "选择要打印的文件",
            Multiselect = true,
            Filter = "支持的文件|*.pdf;*.doc;*.docx;*.rtf;*.xls;*.xlsx;*.xlsm;*.csv;*.ppt;*.pptx;*.pps;*.ppsx;*.jpg;*.jpeg;*.png;*.webp;*.bmp;*.gif;*.tif;*.tiff;*.heic;*.txt;*.log;*.md|所有文件|*.*",
        };
        if (dlg.ShowDialog() == true)
        {
            var items = await _import.ImportFilesAsync(dlg.FileNames);
            foreach (var item in items)
            {
                item.Order = Files.Count;
                SubscribeFile(item);
                Files.Add(item);
            }
            if (SelectedFile == null && Files.Count > 0) SelectedFile = Files[0];
            UpdateSummary();
            // 触发转换（与首页导入一致），完成后通过属性通知刷新状态列与预览
            _ = Task.Run(async () => await ConvertAllPendingAsync(print: false));
        }
    }

    [RelayCommand]
    private void RemoveFile()
    {
        if (SelectedFile == null) return;
        Files.Remove(SelectedFile);
        SelectedFile = Files.FirstOrDefault();
        UpdateSummary();
    }

    [RelayCommand]
    private void MoveUp()
    {
        var i = Files.IndexOf(SelectedFile!);
        if (i <= 0) return;
        (Files[i], Files[i - 1]) = (Files[i - 1], Files[i]);
        Reorder();
    }

    [RelayCommand]
    private void MoveDown()
    {
        var i = Files.IndexOf(SelectedFile!);
        if (i < 0 || i >= Files.Count - 1) return;
        (Files[i], Files[i + 1]) = (Files[i + 1], Files[i]);
        Reorder();
    }

    private void Reorder()
    {
        for (var i = 0; i < Files.Count; i++) Files[i].Order = i;
        CurrentProject.ReorderBy(Files.Select(f => f.Id).ToList());
        UpdateSummary();
    }

    [RelayCommand]
    private void ToggleEnable()
    {
        if (SelectedFile != null) SelectedFile.IsEnabled = !SelectedFile.IsEnabled;
        UpdateSummary();
    }

    [RelayCommand]
    private void ResetSettings()
    {
        if (SelectedFile == null) return;
        SelectedFile.Settings = new FilePrintSettings();
        OnSelectedFileChanged(SelectedFile);
        RaiseSettingsChanged();
    }

    public void ApplyTemplate(PrintTemplate template)
    {
        foreach (var f in Files)
        {
            if (template.TargetDocumentType == null || template.TargetDocumentType == f.DocumentType)
                f.Settings = template.Settings.Clone();
        }
        RaiseSettingsChanged();
        UpdateSummary();
    }

    // ---------- 打印参数（PRD 15） ----------

    public IReadOnlyList<DuplexMode> DuplexOptions { get; } = new[]
    {
        DuplexMode.OneSided, DuplexMode.TwoSidedLongEdge, DuplexMode.TwoSidedShortEdge,
    };
    public IReadOnlyList<ColorMode> ColorOptions { get; } = new[]
    {
        ColorMode.Color, ColorMode.Grayscale, ColorMode.BlackWhite, ColorMode.Default,
    };
    public IReadOnlyList<OrientationMode> OrientationOptions { get; } = new[]
    {
        OrientationMode.Auto, OrientationMode.Portrait, OrientationMode.Landscape, OrientationMode.KeepOriginal,
    };
    public IReadOnlyList<ScaleMode> ScaleOptions { get; } = new[]
    {
        ScaleMode.ActualSize, ScaleMode.FitToPrintableArea, ScaleMode.FitToPaper, ScaleMode.FillPaper,
        ScaleMode.ShrinkOversized, ScaleMode.Custom, ScaleMode.AutoRotateAndCenter,
    };
    public IReadOnlyList<PrintQualityMode> QualityOptions { get; } = new[]
    {
        PrintQualityMode.Default, PrintQualityMode.Draft, PrintQualityMode.Standard, PrintQualityMode.High,
    };
    public IReadOnlyList<int> PagesPerSheetOptions { get; } = new[] { 1, 2, 4, 6, 9, 16 };
    public IReadOnlyList<TextRenderMode> RenderModeOptions { get; } = new[] { TextRenderMode.PlainText, TextRenderMode.Markdown };

    /// <summary>打印机变化 → 加载能力（PRD 14.3）</summary>
    public void OnSelectedPrinterChanged(string printerName)
    {
        PaperSizes.Clear();
        PaperSources.Clear();
        MediaTypes.Clear();
        DpiValues.Clear();
        if (string.IsNullOrEmpty(printerName) || SelectedFile == null) return;
        try
        {
            var caps = _capability.GetCapabilities(printerName);
            foreach (var p in caps.PaperSizes) PaperSizes.Add(p);
            foreach (var s in caps.PaperSources) PaperSources.Add(s);
            foreach (var m in caps.MediaTypes) MediaTypes.Add(m);
            foreach (var d in caps.Resolutions.OrderBy(x => x)) DpiValues.Add(d);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "获取打印机能力失败：{Printer}", printerName);
        }
    }

    public void RaiseSettingsChanged()
    {
        OnPropertyChanged(nameof(SelectedFile));
        OnPropertyChanged(nameof(SelectedFileSettings));
        OnPropertyChanged(nameof(SelectedFileExcel));
        OnPropertyChanged(nameof(SelectedFilePowerPoint));
        OnPropertyChanged(nameof(SelectedFileImage));
        OnPropertyChanged(nameof(SelectedFileText));
        UpdateSummary();
    }

    public FilePrintSettings? SelectedFileSettings => SelectedFile?.Settings;
    public ExcelPrintSettings? SelectedFileExcel => SelectedFile?.Settings.Excel;
    public PowerPointPrintSettings? SelectedFilePowerPoint => SelectedFile?.Settings.PowerPoint;
    public ImagePrintSettings? SelectedFileImage => SelectedFile?.Settings.Image;
    public TextPrintSettings? SelectedFileText => SelectedFile?.Settings.Text;

    // ---------- 摘要 / 保存（PRD 11.4 / 24） ----------

    private void UpdateSummary()
    {
        var enabled = Files.Where(f => f.IsEnabled).ToList();
        var totalOriginal = enabled.Sum(f => f.OriginalPageCount ?? 0);
        var totalOutput = enabled.Sum(f => f.OutputPageCount ?? f.OriginalPageCount ?? 0);
        var printers = enabled.Select(f => f.Settings.PrinterName).Where(n => !string.IsNullOrEmpty(n)).Distinct().Count();
        SummaryLine = $"{Files.Count} 个文件 | 原始 {totalOriginal} 页 | 最终 {totalOutput} 页 | {printers} 台打印机";
        CurrentProject.Files = Files.ToList();
        CurrentProject.UpdatedAt = DateTimeOffset.Now;
    }

    [RelayCommand]
    private void SaveTask()
    {
        CurrentProject.Name = ProjectName;
        CurrentProject.Files = Files.ToList();
        CurrentProject.UpdatedAt = DateTimeOffset.Now;
        _history.SaveProject(CurrentProject);
        MessageBox.Show($"任务「{ProjectName}」已保存到历史记录。", "批量打印助手",
            MessageBoxButton.OK, MessageBoxImage.Information);
    }

    [RelayCommand]
    private void ExportPdf()
    {
        if (SelectedFile == null) return;
        var dlg = new SaveFileDialog
        {
            Title = "导出为 PDF",
            FileName = Path.GetFileNameWithoutExtension(SelectedFile.FilePath) + ".pdf",
            Filter = "PDF 文件|*.pdf",
        };
        if (dlg.ShowDialog() != true) return;
        var src = SelectedFile.DocumentType == DocumentType.Pdf
            ? SelectedFile.FilePath
            : SelectedFile.ConvertedPdfPath;
        if (string.IsNullOrEmpty(src) || !File.Exists(src))
        {
            MessageBox.Show("该文件尚未转换完成，请稍后重试。", "批量打印助手");
            return;
        }
        try { File.Copy(src, dlg.FileName, true); } catch (Exception ex) { MessageBox.Show(ex.Message, "导出失败"); }
    }

    // ---------- 打印前检查与一键打印（PRD 20） ----------

    /// <summary>转换所有尚未转换的文件（并发限制 PRD 12.4）</summary>
    public async Task ConvertAllPendingAsync(bool print)
    {
        var pending = Files.Where(f => f.IsEnabled
            && f.ProcessStatus is FileProcessStatus.WaitingConvert or FileProcessStatus.WaitingParse
            || f.ProcessStatus == FileProcessStatus.ConvertFailed && print).ToList();
        if (pending.Count == 0) return;

        IsBusy = true;
        BusyMessage = "正在准备转换…";
        var total = pending.Count;
        var done = 0;
        var tasks = pending.Select(async f =>
        {
            f.ProcessStatus = FileProcessStatus.Converting;
            await _convertGate.WaitAsync();
            try
            {
                await _conversion.ConvertToPrintableAsync(f);
                App.Current.Dispatcher.InvokeAsync(() =>
                {
                    done++;
                    BusyMessage = $"正在转换（{done}/{total}）：{f.DisplayName}";
                    // 转换完成立即刷新当前选中文件的预览（PRD 11.2）
                    if (SelectedFile == f) UpdatePreviewAsync();
                });
            }
            finally
            {
                _convertGate.Release();
            }
        });
        await Task.WhenAll(tasks);
        IsBusy = false;
        BusyMessage = "";
        UpdateSummary();
    }

    [RelayCommand]
    private async Task PreflightAsync()
    {
        _logger.LogInformation("打印前检查被触发（文件数 {Count}）", Files.Count);
        try
        {
            await ConvertAllPendingAsync(print: true);
            CurrentProject.Name = ProjectName;
            CurrentProject.Files = Files.ToList();
            var summary = _session.RunPreflight(CurrentProject);
            ShowPreflight(summary, start: false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "打印前检查失败");
            PrintStatus = $"打印前检查失败：{ex.Message}";
            MessageBox.Show($"打印前检查失败：\n{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    [RelayCommand]
    private async Task PrintAllAsync()
    {
        _logger.LogInformation("一键批量打印被触发（文件数 {Count}）", Files.Count);
        try
        {
            await ConvertAllPendingAsync(print: true);
            CurrentProject.Name = ProjectName;
            CurrentProject.Files = Files.ToList();

            var summary = _session.RunPreflight(CurrentProject);
            if (summary.ErrorCount > 0)
            {
                var msg = string.Join("\n", summary.Errors);
                var r = MessageBox.Show($"存在 {summary.ErrorCount} 个错误，无法打印：\n{msg}\n\n仍要继续吗？",
                    "打印前检查", MessageBoxButton.YesNo, MessageBoxImage.Warning);
                if (r != MessageBoxResult.Yes) return;
            }
            else if (summary.WarningCount > 0)
            {
                var msg = string.Join("\n", summary.Warnings);
                var r = MessageBox.Show($"存在 {summary.WarningCount} 个警告：\n{msg}\n\n是否继续？",
                    "打印前检查", MessageBoxButton.YesNo, MessageBoxImage.Information);
                if (r != MessageBoxResult.Yes) return;
            }

            var ok = ShowPreflight(summary, start: true);
            if (!ok) return;

            IsPrinting = true;
            PrintStatus = "正在提交…";
            try
            {
                await _session.StartPrintAsync(CurrentProject);
            }
            catch (Exception ex)
            {
                PrintStatus = $"打印失败：{ex.Message}";
                MessageBox.Show(ex.Message, "打印失败", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                IsPrinting = false;
                if (CurrentProject.Status is BatchProjectStatus.AllCompleted or BatchProjectStatus.PartiallyCompleted)
                {
                    _history.MarkPrinted(CurrentProject);
                    PrintStatus = "任务已提交至打印队列（详见打印队列页面）";
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "一键批量打印失败");
            PrintStatus = $"打印失败：{ex.Message}";
            MessageBox.Show($"一键批量打印失败：\n{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private bool ShowPreflight(PrintCheckSummary summary, bool start)
    {
        var msg = new System.Text.StringBuilder();
        msg.AppendLine($"批量任务：{summary.ProjectName}");
        msg.AppendLine($"文件数量：{summary.FileCount}");
        msg.AppendLine($"最终页数：{summary.FinalPageCount}");
        msg.AppendLine($"系统打印任务：{summary.JobCount}");
        msg.AppendLine($"使用打印机：{summary.PrinterCount} 台");
        msg.AppendLine($"预计纸张：{summary.EstimatedSheets} 张");
        foreach (var j in summary.Jobs)
            msg.AppendLine($"  · {j.PrinterName}：{j.Pages} 页 {j.PaperSize} {j.Mode}");
        msg.AppendLine($"警告：{summary.WarningCount}　错误：{summary.ErrorCount}");
        foreach (var w in summary.Warnings.Take(5)) msg.AppendLine($"  ⚠ {w}");
        foreach (var e in summary.Errors.Take(5)) msg.AppendLine($"  ✗ {e}");

        _logger.LogInformation("显示打印前检查弹窗（start={Start}, 任务数={Jobs}）", start, summary.JobCount);
        var r = MessageBox.Show(msg.ToString(), start ? "确认开始打印" : "打印前检查",
            MessageBoxButton.OKCancel, summary.ErrorCount > 0 ? MessageBoxImage.Warning : MessageBoxImage.Information);
        _logger.LogInformation("弹窗结果：{Result}", r);
        return r == MessageBoxResult.OK;
    }

    private void OnPrintProgress(object? sender, PrintProgressEventArgs e)
    {
        App.Current.Dispatcher.InvokeAsync(() =>
        {
            PrintStatus = e.Message;
            if (e.Pause)
            {
                var r = MessageBox.Show($"{e.Message}\n\n完成后点击“确定”继续打印。", "打印暂停",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                if (r == MessageBoxResult.OK) _session.Resume(e.Job?.Id);
            }
        });
    }
}
