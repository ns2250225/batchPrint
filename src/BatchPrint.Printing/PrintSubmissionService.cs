using System.IO;
using System.Printing;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using BatchPrint.Core.Models;
using BatchPrint.Core.Services;
using Microsoft.Extensions.Logging;

namespace BatchPrint.Printing;

/// <summary>静默打印提交服务（PRD 28.7 / 20.2）：不弹系统打印窗口，直接向 Spooler 提交</summary>
public sealed class PrintSubmissionService : IPrintSubmissionService
{
    private readonly ILogger<PrintSubmissionService> _logger;
    private readonly IPrintPageRenderer _pageRenderer;

    public PrintSubmissionService(ILogger<PrintSubmissionService> logger, IPrintPageRenderer pageRenderer)
    {
        _logger = logger;
        _pageRenderer = pageRenderer;
    }

    public Task<int> SubmitAsync(PlannedPrintJob job, IReadOnlyList<PrintFileItem> files, CancellationToken ct = default)
    {
        // XPS 写入要求 STA 线程
        var tcs = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                var jobId = SubmitCore(job, files, ct);
                tcs.TrySetResult(jobId);
            }
            catch (OperationCanceledException)
            {
                tcs.TrySetCanceled();
            }
            catch (Exception ex)
            {
                tcs.TrySetException(ex);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Name = $"PrintSubmit-{job.Id:N}";
        thread.Start();
        return tcs.Task;
    }

    private int SubmitCore(PlannedPrintJob job, IReadOnlyList<PrintFileItem> files, CancellationToken ct)
    {
        // 1. 渲染所有页面位图（PRD 17.2 栅格化打印路径）。
        //    渲染 DPI 必须不低于打印机输出分辨率，否则位图放大打印会模糊；
        //    同时设上限防止 A4@600DPI（约 140MB/页）内存溢出。
        var renderDpi = Math.Clamp(job.Ticket.Dpi ?? 300, 300, 450);
        var pages = _pageRenderer.RenderForPrintAsync(job, files, renderDpi, ct).GetAwaiter().GetResult();
        if (pages.Count == 0) throw new InvalidOperationException("任务没有可打印的页面");

        // 2. 打开打印队列并构建 PrintTicket
        using var server = new LocalPrintServer();
        using var queue = server.GetPrintQueue(job.PrinterName);
        queue.Refresh();

        // 提交前兜底校验纸张支持（PRD 22.1）：驱动不支持时给出明确中文错误，而非 Win32 晦涩异常
        ValidatePaperSupport(queue, job);

        var ticket = PrintTicketBuilder.Build(queue, job.Ticket);

        // 3. 构建 FixedDocument（每张纸一个页面，位图 Uniform 适配）
        var doc = BuildFixedDocument(pages);

        // 4. 直接静默打印（XpsDocumentWriter 应用 PrintTicket，不弹系统窗口，PRD 20.2）
        try
        {
            var writer = PrintQueue.CreateXpsDocumentWriter(queue);
            if (writer == null) throw new InvalidOperationException("无法创建 XPS 打印写入器");

            // 提交前记录队列中已有的最新任务提交时间（排除旧任务，降低误配）
            queue.Refresh();
            var maxExisting = queue.GetPrintJobInfoCollection()
                .Select(j => j.TimeJobSubmitted)
                .DefaultIfEmpty(DateTime.MinValue)
                .Max();

            writer.Write(doc, ticket);

            // 5. 枚举队列获取 Windows Job ID（PRD 20.2 / 21.1）——等待 spooler 完成注册。
            //    仅匹配提交时间晚于既有任务的 job；同一打印机提交为串行，跨打印机在各队列枚举天然隔离。
            for (var i = 0; i < 5; i++)
            {
                Thread.Sleep(1000);
                queue.Refresh();
                var candidates = queue.GetPrintJobInfoCollection()
                    .Where(j => j.TimeJobSubmitted > maxExisting)
                    .OrderByDescending(j => j.TimeJobSubmitted)
                    .ToList();
                if (candidates.Count > 0)
                {
                    var matchedJob = candidates[0];
                    _logger.LogInformation("打印任务已提交：JobName={Name}, JobId={Id}", matchedJob.Name, matchedJob.JobIdentifier);
                    return matchedJob.JobIdentifier;
                }
            }
            _logger.LogWarning("提交后未在队列中找到新任务（打印机 {Printer}）", job.PrinterName);
            return -1;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "提交打印任务失败（打印机 {Printer}）", job.PrinterName);
            throw new InvalidOperationException($"提交打印任务失败：{ex.Message}", ex);
        }
    }

    /// <summary>提交前校验纸张是否在打印机能力范围内；不支持时抛明确错误（PRD 22.1 打印前检查）</summary>
    private static void ValidatePaperSupport(PrintQueue queue, PlannedPrintJob job)
    {
        if (string.IsNullOrEmpty(job.Ticket.PaperSize)) return;
        PrintCapabilities? caps;
        try { caps = queue.GetPrintCapabilities(); }
        catch { return; } // 能力读取失败时交由驱动自行处理
        var supported = caps?.PageMediaSizeCapability?
            .Select(p => p.PageMediaSizeName?.ToString())
            .Where(n => !string.IsNullOrEmpty(n))
            .Cast<string>()
            .ToList() ?? new();
        if (supported.Count == 0) return;

        var requested = PrintTicketBuilder.ToPageMediaSize(job.Ticket.PaperSize)?.PageMediaSizeName?.ToString();
        var ok = !string.IsNullOrEmpty(requested)
                 && supported.Any(s => string.Equals(s, requested, StringComparison.OrdinalIgnoreCase));
        if (ok) return;

        throw new InvalidOperationException(
            $"打印机「{job.PrinterName}」不支持纸张「{job.Ticket.PaperSize}」。\n可用纸张：{string.Join("、", supported)}\n" +
            "请在纸张栏选择支持的尺寸，或使用“打印前检查”自动调整为最接近的可用纸张。");
    }

    private static FixedDocument BuildFixedDocument(IReadOnlyList<RenderedPage> pages)
    {
        var doc = new FixedDocument();
        foreach (var page in pages)
        {
            var width = PaperSizes.MmToDiu(page.PageWidthMm);
            var height = PaperSizes.MmToDiu(page.PageHeightMm);
            var fixedPage = new FixedPage { Width = width, Height = height };

            using (var ms = new MemoryStream(page.PngData))
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.StreamSource = ms;
                bmp.EndInit();
                bmp.Freeze();

                var img = new System.Windows.Controls.Image
                {
                    Source = bmp,
                    Stretch = Stretch.Uniform,
                    Margin = new System.Windows.Thickness(0),
                };
                System.Windows.Controls.Canvas.SetLeft(img, 0);
                System.Windows.Controls.Canvas.SetTop(img, 0);
                img.Width = width;
                img.Height = height;
                fixedPage.Children.Add(img);
            }

            var pageContent = new PageContent();
            ((System.Windows.Markup.IAddChild)pageContent).AddChild(fixedPage);
            doc.Pages.Add(pageContent);
        }
        return doc;
    }
}
