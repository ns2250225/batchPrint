using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.IO;
using BatchPrint.Core.Enums;
using BatchPrint.Core.Models;
using BatchPrint.Core.Services;
using BatchPrint.Core.Text;
using BatchPrint.Core.Utils;
using BatchPrint.Imaging;
using BatchPrint.LibreOffice;
using BatchPrint.Office;
using BatchPrint.Pdf;
using Microsoft.Extensions.Logging;

namespace BatchPrint.App.Services;

/// <summary>
/// 文档转换服务（PRD 28.2 / 16 三层转换策略）：
/// 1) Microsoft Office 原生（Worker 子进程隔离）
/// 2) LibreOffice Headless
/// 3) 应用内直接处理（图片/TXT/CSV → PDF）
/// </summary>
public sealed class DocumentConversionService : IDocumentConversionService
{
    private readonly ILogger<DocumentConversionService> _logger;
    private readonly IPdfRenderService _pdf;
    private readonly ICacheService _cache;
    private readonly ISettingsService _settings;

    public DocumentConversionService(
        ILogger<DocumentConversionService> logger,
        IPdfRenderService pdf,
        ICacheService cache,
        ISettingsService settings)
    {
        _logger = logger;
        _pdf = pdf;
        _cache = cache;
        _settings = settings;
    }

    public async Task<ParseResult> ParseAsync(PrintFileItem item, CancellationToken ct = default)
    {
        try
        {
            if (!File.Exists(item.FilePath))
                return new ParseResult { Success = false, Error = "源文件不存在" };

            return item.DocumentType switch
            {
                DocumentType.Pdf => ParsePdf(item),
                DocumentType.Image => ParseImage(item),
                DocumentType.Text => ParseText(item),
                _ => new ParseResult { Success = true }, // Office：页数在转换后得知
            };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "解析文件失败 {File}", item.FilePath);
            return new ParseResult { Success = false, Error = ex.Message };
        }
    }

    private ParseResult ParsePdf(PrintFileItem item)
    {
        try
        {
            using var doc = _pdf.Open(item.FilePath, item.Password);
            return new ParseResult { Success = true, PageCount = _pdf.GetPageCount(doc) };
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("密码"))
        {
            return new ParseResult { Success = false, IsEncrypted = true, Error = "PDF 已加密，需要密码" };
        }
        catch (Exception ex)
        {
            return new ParseResult { Success = false, Error = ex.Message };
        }
    }

    private ParseResult ParseImage(PrintFileItem item)
    {
        var pages = ImageDecoder.DecodePages(item.FilePath);
        return new ParseResult { Success = pages.Count > 0, PageCount = pages.Count };
    }

    private ParseResult ParseText(PrintFileItem item)
    {
        var data = File.ReadAllBytes(item.FilePath);
        if (TextPagination.LooksBinary(data))
            return new ParseResult { Success = false, Error = "文件为二进制格式，无法作为文本打印" };
        var content = EncodingDetector.Detect(data).GetString(data);
        var pages = TextPagination.Paginate(content, item.Settings.Text);
        return new ParseResult { Success = true, PageCount = pages.Count };
    }

    public async Task<ConversionResult> ConvertToPrintableAsync(PrintFileItem item, CancellationToken ct = default)
    {
        if (!File.Exists(item.FilePath))
            return new ConversionResult { Success = false, Error = "源文件不存在" };

        try
        {
            var result = item.DocumentType switch
            {
                DocumentType.Pdf => await ConvertPdfAsync(item, ct),
                DocumentType.Image => await ConvertImageAsync(item, ct),
                DocumentType.Text => await ConvertTextAsync(item, ct),
                DocumentType.Excel when Path.GetExtension(item.FilePath).Equals(".csv", StringComparison.OrdinalIgnoreCase)
                    => await ConvertCsvAsync(item, ct),
                _ => await ConvertOfficeAsync(item, ct),
            };
            if (result.Success)
            {
                item.ConvertedPdfPath = result.PdfPath;
                item.ConversionEngine = result.Engine;
                item.OriginalPageCount ??= result.PageCount;
                item.ProcessStatus = FileProcessStatus.Ready;
            }
            return result;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "转换失败 {File}", item.FilePath);
            return new ConversionResult { Success = false, Error = ex.Message };
        }
    }

    private Task<ConversionResult> ConvertPdfAsync(PrintFileItem item, CancellationToken ct)
    {
        // PDF 直接打印（PRD 17.2 路径 A/B 由渲染层决定）
        try
        {
            using var doc = _pdf.Open(item.FilePath, item.Password);
            var count = _pdf.GetPageCount(doc);
            return Task.FromResult(new ConversionResult
            {
                Success = true,
                PdfPath = item.FilePath,
                PageCount = count,
                Engine = ConversionEngine.BuiltIn,
            });
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("密码"))
        {
            return Task.FromResult(new ConversionResult { Success = false, RequiresPassword = true, Error = "PDF 已加密，需要密码" });
        }
    }

    private Task<ConversionResult> ConvertImageAsync(PrintFileItem item, CancellationToken ct)
    {
        var pages = ImageDecoder.DecodePages(item.FilePath);
        if (pages.Count == 0)
            return Task.FromResult(new ConversionResult { Success = false, Error = "图片解码失败" });

        var (paperW, paperH) = GetPaper(item.Settings.PaperSize, item.Settings.Orientation);
        // 按图片设置的分辨率渲染（默认 300 DPI，保证打印清晰度）
        var dpi = Math.Clamp(item.Settings.Image.Dpi <= 0 ? 300 : item.Settings.Image.Dpi, 200, 600);
        var imposed = ImageImposer.Impose(item.Settings.Image, pages, paperW, paperH, dpi, new[] { item.FilePath });
        var pdfPath = _cache.CreateTempFile(".pdf", "img");
        var bitmaps = imposed.Select(b => (b, paperW, paperH)).ToList();
        SkiaPdfBuilder.CreatePdfFromBitmaps(pdfPath, bitmaps);
        return Task.FromResult(new ConversionResult
        {
            Success = true,
            PdfPath = pdfPath,
            PageCount = imposed.Count,
            Engine = ConversionEngine.BuiltIn,
        });
    }

    private Task<ConversionResult> ConvertTextAsync(PrintFileItem item, CancellationToken ct)
    {
        var data = File.ReadAllBytes(item.FilePath);
        if (TextPagination.LooksBinary(data))
            return Task.FromResult(new ConversionResult { Success = false, Error = "文件为二进制格式" });

        var encoding = EncodingDetector.Detect(data);
        item.Settings.Text.Encoding = encoding.WebName;
        var content = encoding.GetString(data);
        var pdfPath = _cache.CreateTempFile(".pdf", "txt");
        var (paperW, paperH) = GetPaper(item.Settings.PaperSize, item.Settings.Orientation);
        SkiaPdfBuilder.CreatePdfFromText(pdfPath, content, item.DisplayName, item.Settings.Text, paperW, paperH);
        var count = TextPagination.Paginate(content, item.Settings.Text, paperW, paperH).Count;
        return Task.FromResult(new ConversionResult
        {
            Success = true,
            PdfPath = pdfPath,
            PageCount = count,
            Engine = ConversionEngine.BuiltIn,
        });
    }

    private async Task<ConversionResult> ConvertCsvAsync(PrintFileItem item, CancellationToken ct)
    {
        // CSV 优先 Excel/LibreOffice，失败按文本处理（PRD 7.3）
        var officeResult = await ConvertOfficeAsync(item, ct);
        if (officeResult.Success) return officeResult;
        return await ConvertTextAsync(item, ct);
    }

    /// <summary>Office 文件：三层策略（PRD 16.1）</summary>
    private async Task<ConversionResult> ConvertOfficeAsync(PrintFileItem item, CancellationToken ct)
    {
        var mode = _settings.Get().ConversionMode;
        var workerExe = WorkerPath();
        var canOffice = OfficeDetector.IsWordInstalled() && item.DocumentType == DocumentType.Word
                        || OfficeDetector.IsExcelInstalled() && item.DocumentType == DocumentType.Excel
                        || OfficeDetector.IsPowerPointInstalled() && item.DocumentType == DocumentType.PowerPoint;
        var soffice = _settings.Get().LibreOfficePath ?? LibreOfficeDetector.FindExecutable();
        var canLibre = !string.IsNullOrEmpty(soffice) && File.Exists(soffice);

        // 决策（PRD 16.3 转换模式设置）
        var useOfficeFirst = mode switch
        {
            ConversionMode.OnlyOffice => true,
            ConversionMode.PreferOffice => true,
            ConversionMode.OnlyLibreOffice => false,
            ConversionMode.PreferLibreOffice => false,
            _ => canOffice, // Auto：Office 优先
        };
        if (mode == ConversionMode.OnlyOffice && !canOffice)
            return new ConversionResult { Success = false, Error = "未安装对应 Microsoft Office 组件，且当前设置为仅使用 Office" };
        if (mode == ConversionMode.OnlyLibreOffice && !canLibre)
            return new ConversionResult { Success = false, Error = "LibreOffice 不可用，且当前设置为仅使用 LibreOffice" };

        var outputDir = Path.Combine(_cache.ConvertedDirectory, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(outputDir);

        if (useOfficeFirst && canOffice)
        {
            var r = await RunWorkerAsync(workerExe, item, "office", soffice, outputDir, ct);
            if (r.Success) return r;
            if (mode is ConversionMode.OnlyOffice or ConversionMode.PreferOffice) return r; // 不降级
            _logger.LogWarning("Office 转换失败，回退 LibreOffice：{Error}", r.Error);
        }
        if (canLibre)
        {
            var r = await RunWorkerAsync(workerExe, item, "libreoffice", soffice, outputDir, ct);
            if (r.Success) return r;
            if (mode == ConversionMode.OnlyLibreOffice) return r;
            _logger.LogWarning("LibreOffice 转换失败：{Error}", r.Error);
        }
        return new ConversionResult
        {
            Success = false,
            Error = "Office 与 LibreOffice 均转换失败。建议使用原始 Office 软件将文件另存为 PDF 后重新添加（PRD 16.1 第三层）",
            Warnings = new[]
            {
                new PrintWarning
                {
                    Code = "CONVERT", Level = WarningLevel.Error,
                    Message = "该文件无法正确转换，请另存为 PDF 后重新添加",
                },
            },
        };
    }

    private async Task<ConversionResult> RunWorkerAsync(string workerExe, PrintFileItem item, string engine, string? soffice, string outputDir, CancellationToken ct)
    {
        var settingsJson = JsonSerializer.Serialize(item.Settings);
        var psi = new ProcessStartInfo(workerExe)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            Arguments = $"convert --engine {engine} --type {item.DocumentType} --input \"{item.FilePath}\" --output \"{outputDir}\" --settings \"{settingsJson.Replace("\"", "\\\"")}\" --timeout 120"
                        + (engine == "libreoffice" && !string.IsNullOrEmpty(soffice) ? $" --soffice \"{soffice}\"" : string.Empty),
        };
        try
        {
            using var p = Process.Start(psi) ?? throw new InvalidOperationException("无法启动转换子进程");
            var stdoutTask = p.StandardOutput.ReadToEndAsync(ct);
            var stderrTask = p.StandardError.ReadToEndAsync(ct);
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(130));
            await p.WaitForExitAsync(timeoutCts.Token);
            var stdout = await stdoutTask;
            var stderr = await stderrTask;

            if (p.ExitCode != 0)
            {
                _logger.LogWarning("Worker 转换失败 exit={Exit} err={Err}", p.ExitCode, stderr);
                var parsed = TryParse(stdout);
                return new ConversionResult
                {
                    Success = false,
                    Error = parsed?.Error ?? (string.IsNullOrWhiteSpace(stderr) ? "转换失败" : stderr),
                };
            }
            var result = TryParse(stdout);
            if (result == null || string.IsNullOrEmpty(result.PdfPath) || !File.Exists(result.PdfPath))
                return new ConversionResult { Success = false, Error = "转换子进程未返回有效 PDF" };
            return new ConversionResult
            {
                Success = true,
                PdfPath = result.PdfPath,
                PageCount = result.PageCount,
                Engine = result.Engine == "libreoffice" ? ConversionEngine.LibreOffice : ConversionEngine.MicrosoftOffice,
            };
        }
        catch (OperationCanceledException)
        {
            return new ConversionResult { Success = false, Error = "转换超时（PRD 32.6）" };
        }
        catch (Exception ex)
        {
            return new ConversionResult { Success = false, Error = ex.Message };
        }
    }

    private static WorkerResult? TryParse(string json)
    {
        try { return JsonSerializer.Deserialize<WorkerResult>(json); }
        catch { return null; }
    }

    private static string WorkerPath()
    {
        // 单文件模式下 AppContext.BaseDirectory 是临时解压目录，必须优先用 exe 真实所在目录
        var candidates = new[]
        {
            Environment.ProcessPath != null ? Path.GetDirectoryName(Environment.ProcessPath) : null,
            AppContext.BaseDirectory,
        };
        foreach (var dir in candidates)
        {
            if (dir == null) continue;
            var p = Path.Combine(dir, "BatchPrint.Worker.exe");
            if (File.Exists(p)) return p;
        }
        // 开发环境回退：源码树的 Debug 输出
        var dev = Path.Combine(AppContext.BaseDirectory, "..\\..\\..\\..\\BatchPrint.Worker\\bin\\Debug\\net8.0-windows\\BatchPrint.Worker.exe");
        return File.Exists(dev) ? Path.GetFullPath(dev) : Path.Combine(AppContext.BaseDirectory, "BatchPrint.Worker.exe");
    }

    private static (double W, double H) GetPaper(string name, OrientationMode orientation)
    {
        var (w, h) = BatchPrint.Pdf.PrintPageRenderer.GetPaperSize(name);
        if (orientation == OrientationMode.Landscape && h > w) return (h, w);
        if (orientation == OrientationMode.Portrait && w > h) return (h, w);
        return (w, h);
    }
}

internal sealed class WorkerResult
{
    public bool Success { get; set; }
    public string? PdfPath { get; set; }
    public int PageCount { get; set; }
    public string? Engine { get; set; }
    public string? Error { get; set; }
}
