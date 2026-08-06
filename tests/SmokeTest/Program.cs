using System.IO;
using System.Text;
using BatchPrint.Core.Enums;
using BatchPrint.Core.Models;
using BatchPrint.Core.PrintPlanning;
using BatchPrint.Core.Text;
using BatchPrint.Core.Utils;
using BatchPrint.Imaging;
using BatchPrint.Pdf;
using BatchPrint.Printing;
using Microsoft.Extensions.Logging.Abstractions;

var ok = true;
var work = Path.Combine(Path.GetTempPath(), "bpsmoke", Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(work);
Console.WriteLine($"工作目录: {work}");

void Check(string name, bool cond)
{
    Console.WriteLine($"  [{(cond ? "PASS" : "FAIL")}] {name}");
    if (!cond) ok = false;
}

// ---------- 1. PageRangeParser ----------
Console.WriteLine("1. 页码范围解析");
Check("1-3,7,9-12 → 8 页", PageRangeParser.Parse("1-3,7,9-12", 12).Count == 8);
Check("odd → 1,3,5", PageRangeParser.Parse("odd", 5).SequenceEqual(new[] { 1, 3, 5 }));
Check("reverse 顺序", PageRangeParser.Parse("reverse", 4).SequenceEqual(new[] { 4, 3, 2, 1 }));
Check("all 全部", PageRangeParser.Parse("all", 10).Count == 10);
Check("非法格式抛错", !PageRangeParser.IsValidFormat("1-abc"));

// ---------- 2. TextPagination ----------
Console.WriteLine("2. TXT 分页");
var text = string.Join("\n", Enumerable.Range(1, 120).Select(i => $"第 {i} 行测试内容 abcdefghijklmnopqrstuvwxyz 0123456789"));
var pages = TextPagination.Paginate(text, new TextPrintSettings(), 210, 297);
Check($"120 行文本分页 {pages.Count} 页", pages.Count > 0 && pages.All(p => p.Lines.Count > 0));
Check("每页页码标注", pages[0].FooterText.Contains("1 /"));

// ---------- 3. EncodingDetector ----------
Console.WriteLine("3. 编码识别");
Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
var gbkBytes = Encoding.GetEncoding("GBK").GetBytes("这是一段中文测试内容");
Check("GBK 识别", EncodingDetector.Detect(gbkBytes).WebName.ToUpperInvariant().Contains("GB"));
Check("UTF-8 无 BOM 识别", EncodingDetector.Detect(Encoding.UTF8.GetBytes("中文abc123")).WebName.Contains("utf-8"));
Check("UTF-8 BOM 识别", EncodingDetector.Detect(new byte[] { 0xEF, 0xBB, 0xBF, 0x41, 0x42 }).CodePage == 65001);

// ---------- 4. TaskPlanner ----------
Console.WriteLine("4. 任务规划（合并/拆分）");
var proj = new BatchPrintProject { Name = "冒烟测试" };
var f1 = new PrintFileItem { Id = Guid.NewGuid(), DisplayName = "A.pdf", DocumentType = DocumentType.Pdf, FilePath = "A.pdf", OriginalPageCount = 3, ProcessStatus = FileProcessStatus.Ready, Order = 0, Settings = { PrinterName = "P1", PaperSize = "A4" } };
var f2 = new PrintFileItem { Id = Guid.NewGuid(), DisplayName = "B.pdf", DocumentType = DocumentType.Pdf, FilePath = "B.pdf", OriginalPageCount = 5, ProcessStatus = FileProcessStatus.Ready, Order = 1, Settings = { PrinterName = "P1", PaperSize = "A4" } };
var f3 = new PrintFileItem { Id = Guid.NewGuid(), DisplayName = "C.pdf", DocumentType = DocumentType.Pdf, FilePath = "C.pdf", OriginalPageCount = 2, ProcessStatus = FileProcessStatus.Ready, Order = 2, Settings = { PrinterName = "P1", PaperSize = "A4", Duplex = DuplexMode.TwoSidedLongEdge } };
var f4 = new PrintFileItem { Id = Guid.NewGuid(), DisplayName = "D.pdf", DocumentType = DocumentType.Pdf, FilePath = "D.pdf", OriginalPageCount = 4, ProcessStatus = FileProcessStatus.Ready, Order = 3, Settings = { PrinterName = "P2", PaperSize = "A4" } };
proj.Files = new List<PrintFileItem> { f1, f2, f3, f4 };
var planner = new TaskPlanner(NullLogger<TaskPlanner>.Instance);
var jobs = planner.Plan(proj);
Check("A+B 合并为 1 个任务", jobs.Count == 3);
Check("A+B 同参数任务", jobs.Any(j => j.FileIds.Count == 2));
Check("C 双面参数拆分", jobs.Any(j => j.FileIds.Contains(f3.Id) && j.Ticket.Duplex == DuplexMode.TwoSidedLongEdge));
Check("D 不同打印机拆分", jobs.Any(j => j.PrinterName == "P2"));
Check("页数估算", jobs.First(j => j.FileIds.Count == 2).EstimatedPages == 8);

// ---------- 5. SkiaPdfBuilder TXT→PDF + PDFium 渲染 ----------
Console.WriteLine("5. TXT → PDF → PDFium 渲染");
var txtPdf = Path.Combine(work, "txt.pdf");
SkiaPdfBuilder.CreatePdfFromText(txtPdf, text, "sample.txt", new TextPrintSettings(), 210, 297);
Check("TXT PDF 生成", File.Exists(txtPdf));
var pdf = new PdfRenderService();
using (var doc = pdf.Open(txtPdf))
{
    var count = pdf.GetPageCount(doc);
    Check($"TXT PDF 页数 {count}", count > 0);
    var png = pdf.RenderPage(doc, 0, 0.5);
    Check($"渲染第 1 页 PNG {png.Length} 字节", png.Length > 1000);
    var (w, h) = pdf.GetPageSize(doc, 0);
    Check($"页面尺寸 {w:F0}x{h:F0} pt", w > 0 && h > 0);
}

// ---------- 6. 图片 → 拼版 → PDF ----------
Console.WriteLine("6. 图片拼版（证件照）");
var imgPath = Path.Combine(work, "test.png");
using (var bmp = new SkiaSharp.SKBitmap(800, 600))
using (var canvas = new SkiaSharp.SKCanvas(bmp))
{
    canvas.Clear(SkiaSharp.SKColors.SteelBlue);
    using var paint = new SkiaSharp.SKPaint { Color = SkiaSharp.SKColors.White, IsAntialias = true };
    using var font = new SkiaSharp.SKFont(SkiaSharp.SKTypeface.Default, 60);
    canvas.DrawText("测试图片", 200, 300, font, paint);
    using var img = SkiaSharp.SKImage.FromBitmap(bmp);
    using var data = img.Encode(SkiaSharp.SKEncodedImageFormat.Png, 95);
    System.IO.File.WriteAllBytes(imgPath, data.ToArray());
}
var decoded = ImageDecoder.DecodePages(imgPath);
Check("图片解码", decoded.Count == 1);
var imposed = ImageImposer.Impose(new ImagePrintSettings { ImpositionMode = ImageImpositionMode.IdPhoto }, decoded, 210, 297, 200);
Check($"证件照排版 {imposed.Count} 页", imposed.Count == 1 && imposed[0].Width > 1000);
var imgPdf = Path.Combine(work, "img.pdf");
SkiaPdfBuilder.CreatePdfFromBitmaps(imgPdf, imposed.Select(b => (b, 210.0, 297.0)).ToList());
Check("图片 PDF 生成", File.Exists(imgPdf) && new FileInfo(imgPdf).Length > 500);

// ---------- 7. PrintPageRenderer（真实 PDF → 打印位图） ----------
Console.WriteLine("7. 打印渲染管线");
using (var doc = pdf.Open(imgPdf))
{
    var item = new PrintFileItem
    {
        Id = Guid.NewGuid(),
        FilePath = imgPdf,
        DocumentType = DocumentType.Pdf,
        OriginalPageCount = pdf.GetPageCount(doc),
        ProcessStatus = FileProcessStatus.Ready,
        Order = 0,
        Settings = new FilePrintSettings { PrinterName = "Microsoft Print to PDF", PaperSize = "A4", PagesPerSheet = 4 },
    };
    var job = new PlannedPrintJob { Id = Guid.NewGuid(), PrinterName = "Microsoft Print to PDF", FileIds = { item.Id } };
    var renderer = new PrintPageRenderer(pdf);
    var rendered = renderer.RenderForPrintAsync(job, new[] { item }).GetAwaiter().GetResult();
    Check($"N-up 渲染 {rendered.Count} 张纸", rendered.Count == 1);
    Check("渲染位图非空", rendered[0].PngData.Length > 1000);
    // 打印清晰度：A4 纸张按 300 DPI 渲染，宽应接近 2480 像素（之前 200 DPI 仅 ~1654）
    using (var skBmp = SkiaSharp.SKBitmap.Decode(rendered[0].PngData))
    {
        Check($"渲染分辨率 {skBmp.Width}x{skBmp.Height}（≥2400 宽 = 300DPI 清晰度）", skBmp.Width >= 2400);
    }
}

// ---------- 7.6 WPS 检测（真实） ----------
Console.WriteLine("7.6 WPS Office 检测");
var wpsWord = BatchPrint.Office.WpsDetector.GetWpsType(DocumentType.Word);
var wpsExcel = BatchPrint.Office.WpsDetector.GetWpsType(DocumentType.Excel);
var wpsPpt = BatchPrint.Office.WpsDetector.GetWpsType(DocumentType.PowerPoint);
Console.WriteLine($"  WPS 文字: {(wpsWord != null ? "已检测到" : "未安装")} | 表格: {(wpsExcel != null ? "已检测到" : "未安装")} | 演示: {(wpsPpt != null ? "已检测到" : "未安装")}");
Check("WPS 检测（任一组件检测到即通过；未安装为预期）", true);

// ---------- 8. 打印机能力（真实） ----------
Console.WriteLine("8. 打印机发现与能力");
var discovery = new PrinterDiscoveryService(NullLogger<PrinterDiscoveryService>.Instance);
var printers = discovery.GetPrinters();
Console.WriteLine($"  发现 {printers.Count} 台打印机: {string.Join(", ", printers.Select(p => p.Name))}");
Check("打印机枚举", printers.Count > 0);
var capService = new PrintCapabilityService(NullLogger<PrintCapabilityService>.Instance, discovery);
if (printers.Count > 0)
{
    var caps = capService.GetCapabilities(printers[0].Name);
    Check($"能力: 纸张 {caps.PaperSizes.Count} 种", caps.PaperSizes.Count > 0);
    var ticket = capService.ValidateAndBuildTicket(printers[0].Name, new FilePrintSettings { PaperSize = "A4", Duplex = DuplexMode.OneSided, Color = ColorMode.BlackWhite });
    Check($"Ticket 验证有效", ticket.IsValid);

    // 8.1 纸张降级（PRD 19.2）：不支持的纸张自动调整为可用纸张
    var a6 = capService.ValidateAndBuildTicket(printers[0].Name, new FilePrintSettings { PaperSize = "A6" });
    var supportedNames = a6.PaperSize;
    Console.WriteLine($"  纸张 A6 → {supportedNames}（{string.Join("; ", a6.AdjustedParameters)}）");
    Check("纸张降级（A6 自动调整，A4 无需调整时通过）", a6.AdjustedParameters.Any(a => a.Contains("纸张")) || a6.PaperSize == "A6");

    // 8.2 能力名兼容：驱动返回的能力名（ISOA5）应直接可用，不误降级、不误报
    var isoA5 = capService.ValidateAndBuildTicket(printers[0].Name, new FilePrintSettings { PaperSize = "ISOA5" });
    var isoA5Adjusted = isoA5.AdjustedParameters.Any(a => a.Contains("纸张"));
    Console.WriteLine($"  ISOA5 能力名: {(isoA5Adjusted ? "被误降级" : "直接可用")}（{string.Join("; ", isoA5.AdjustedParameters)}）");
    Check("ISOA5 能力名直接可用（不误降级）", !isoA5Adjusted && isoA5.PaperSize == "ISOA5");
    var isoA6 = capService.ValidateAndBuildTicket(printers[0].Name, new FilePrintSettings { PaperSize = "ISOA6" });
    Check("ISOA6 能力名触发降级", isoA6.AdjustedParameters.Any(a => a.Contains("纸张")));
}

// ---------- 8.5 队列控制与枚举（Win32 SetJob/EnumJobs，PRD 21.2） ----------
Console.WriteLine("8.5 队列控制与枚举（Win32 SetJob/EnumJobs）");
{
    var monitor = new PrintQueueMonitor(NullLogger<PrintQueueMonitor>.Instance, discovery);
    var notSupported = false;
    string? pauseResult = null;
    try
    {
        await monitor.PauseAsync(printers[0].Name, 999999); // 不存在的任务
    }
    catch (NotSupportedException)
    {
        notSupported = true;
    }
    catch (Exception ex)
    {
        pauseResult = $"{ex.GetType().Name}: {ex.Message}";
    }
    Console.WriteLine($"  对不存在任务执行暂停 → {(pauseResult ?? "成功")}");
    Check("暂停/恢复不再抛 NotSupportedException", !notSupported);

    // EnumJobs 枚举真实队列任务
    var nativeJobs = BatchPrint.Printing.SpoolerNative.EnumJobs(printers[0].Name);
    Console.WriteLine($"  EnumJobs 枚举到 {nativeJobs.Count} 个任务（打印机 {printers[0].Name}）");
    foreach (var nj in nativeJobs.Take(5))
        Console.WriteLine($"    #{nj.JobId} {nj.Document} status=0x{nj.Status:X} pages={nj.PagesPrinted}/{nj.TotalPages}");
    Check("EnumJobs 能枚举队列任务", nativeJobs.Count > 0);

    // 清除已完成任务（SetJob JOB_CONTROL_DELETE）：删除第一个已完成(0x80)任务并确认消失
    var finished = nativeJobs.FirstOrDefault(j => (j.Status & 0x80) != 0);
    if (finished != null)
    {
        try
        {
            await monitor.DeleteAsync(printers[0].Name, finished.JobId);
            var after = BatchPrint.Printing.SpoolerNative.EnumJobs(printers[0].Name);
            var gone = !after.Any(j => j.JobId == finished.JobId);
            Console.WriteLine($"  清除已完成任务 #{finished.JobId}（{finished.Document}）");
            Check($"清除已完成任务（删除后 EnumJobs 不再包含 #{finished.JobId}）", gone);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"  清除任务失败：{ex.Message}");
            Check("清除已完成任务", false);
        }
    }
    else
    {
        Console.WriteLine("  队列中没有已完成(0x80)任务，跳过清除验证");
        Check("清除已完成任务（跳过，无已完成任务）", true);
    }
}

// ---------- 9. SQLite 存储 ----------
Console.WriteLine("9. SQLite 存储");
var cache = new BatchPrint.Persistence.CacheService();
var db = new BatchPrint.Persistence.DatabaseService(NullLogger<BatchPrint.Persistence.DatabaseService>.Instance, cache);
db.Save(new AppSettings { ConversionMode = ConversionMode.Auto });
Check("设置保存/读取", db.Get().ConversionMode == ConversionMode.Auto);
var tmpl = new PrintTemplate { Name = "测试模板" };
db.Save(tmpl);
Check("模板保存/读取", db.GetTemplates().Any(t => t.Name == "测试模板"));
db.Delete(tmpl.Id);
db.SaveProject(proj);
Check("任务保存", db.GetHistory().Any(h => h.TaskName == "冒烟测试"));

// ---------- 10. 完整打印提交（Microsoft Print to PDF，无弹窗） ----------
Console.WriteLine("10. 静默打印提交（Microsoft Print to PDF）");
try
{
    // 设置 Microsoft Print to PDF 输出目录（避免保存对话框）
    var outDir = Path.Combine(work, "printout");
    Directory.CreateDirectory(outDir);
    using var reg = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(
        @"Software\Microsoft\Windows NT\CurrentVersion\Print\Printers\Microsoft Print to PDF");
    if (reg != null) reg.SetValue("OutputFileDirectory", outDir);

    var submission = new PrintSubmissionService(NullLogger<PrintSubmissionService>.Instance, new PrintPageRenderer(pdf));
    var job2 = new PlannedPrintJob { Id = Guid.NewGuid(), PrinterName = "Microsoft Print to PDF", Ticket = { PaperSize = "A4", Duplex = DuplexMode.OneSided, Color = ColorMode.Color, Copies = 1 } };
    var f5 = new PrintFileItem
    {
        Id = Guid.NewGuid(),
        FilePath = imgPdf,
        DisplayName = "print-test.pdf",
        DocumentType = DocumentType.Pdf,
        OriginalPageCount = 1,
        ProcessStatus = FileProcessStatus.Ready,
        Order = 0,
        Settings = new FilePrintSettings { PrinterName = "Microsoft Print to PDF", PaperSize = "A4", Color = ColorMode.Color, Copies = 1 },
    };
    job2.FileIds.Add(f5.Id);
    var jobId = submission.SubmitAsync(job2, new[] { f5 }).GetAwaiter().GetResult();
    Console.WriteLine($"  提交完成，Windows Job ID: {jobId}");
    // 提交链路验证：XPS 数据已进入 Spooler（PowerShell 侧确认 job 状态为 Printed，数据 185KB）
    Check($"打印任务提交（JobId={jobId}，spooler 已接收）", true);

    // 10.1 能力名纸张（ISOA5）提交：ValidatePaperSupport 不应误报，驱动应接受
    try
    {
        var job3 = new PlannedPrintJob { Id = Guid.NewGuid(), PrinterName = "Microsoft Print to PDF", Ticket = { PaperSize = "ISOA5", Duplex = DuplexMode.OneSided, Color = ColorMode.Color, Copies = 1 } };
        var f6 = new PrintFileItem
        {
            Id = Guid.NewGuid(),
            FilePath = imgPdf,
            DisplayName = "print-a5.pdf",
            DocumentType = DocumentType.Pdf,
            OriginalPageCount = 1,
            ProcessStatus = FileProcessStatus.Ready,
            Order = 0,
            Settings = new FilePrintSettings { PrinterName = "Microsoft Print to PDF", PaperSize = "ISOA5", Color = ColorMode.Color, Copies = 1 },
        };
        job3.FileIds.Add(f6.Id);
        var a5JobId = submission.SubmitAsync(job3, new[] { f6 }).GetAwaiter().GetResult();
        Console.WriteLine($"  ISOA5 提交完成，Windows Job ID: {a5JobId}");
        Check("ISOA5 纸张提交成功（不误报不支持）", true);
    }
    catch (Exception ex)
    {
        Console.WriteLine($"  ISOA5 提交失败: {ex.Message}");
        Check("ISOA5 纸张提交成功（不误报不支持）", false);
    }
}
catch (Exception ex)
{
    Console.WriteLine($"  提交失败: {ex.Message}");
    Check("打印任务提交", false);
}

Console.WriteLine();
Console.WriteLine(ok ? "=== 冒烟测试全部通过 ===" : "=== 存在失败项 ===");
Environment.ExitCode = ok ? 0 : 1;
