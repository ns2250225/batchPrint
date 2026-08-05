using BatchPrint.Core.Enums;
using BatchPrint.Core.Models;
using BatchPrint.Core.Services;
using BatchPrint.Core.Utils;
using Microsoft.Extensions.Logging;

namespace BatchPrint.Core.PrintPlanning;

/// <summary>打印任务规划引擎（PRD 18：合并/拆分、顺序、暂停点、纸张估算）</summary>
public sealed class TaskPlanner : IPrintPlanningService
{
    private readonly ILogger<TaskPlanner> _logger;

    public TaskPlanner(ILogger<TaskPlanner> logger) => _logger = logger;

    public IReadOnlyList<PlannedPrintJob> Plan(BatchPrintProject project)
    {
        var files = project.Files
            .Where(f => f.IsEnabled && f.ProcessStatus is FileProcessStatus.Ready or FileProcessStatus.HasWarning)
            .OrderBy(f => f.Order)
            .ToList();

        var jobs = new List<PlannedPrintJob>();
        PlannedPrintJob? current = null;
        string? lastKey = null;
        string? lastPaper = null, lastTray = null, lastMedia = null;
        PrintGroup? lastGroup = null;

        foreach (var file in files)
        {
            var key = file.Settings.GetDriverParameterKey();
            var forceIndependent = file.Settings.ForceIndependentJob ||
                                   file.Settings.StartRule == FileStartRule.AlwaysIndependentJob;

            // 判断是否需要新开任务：独立任务 / 参数变化 / 起始规则要求新纸面
            var startNew = forceIndependent || current == null || current.PrinterName != file.Settings.PrinterName;
            if (!startNew && current != null)
            {
                var lastFile = files.FirstOrDefault(f => f.Id == current.FileIds[^1]);
                startNew = lastFile != null && (
                    lastFile.Settings.StartRule == FileStartRule.NewPage ||
                    lastFile.Settings.StartRule == FileStartRule.NewSheetFront ||
                    lastFile.Settings.StartOnNewSheet);
            }

            // 参数不同则拆分（PRD 18.1：按驱动级参数键比较）
            if (!startNew && current != null)
            {
                startNew = lastKey != key;
            }

            // 暂停点：切换纸张/纸盒/介质前（PRD 20.4）—— 记录在上一个任务上。
            // 分组暂停优先级最高，其次介质 > 纸盒 > 纸张；只在未设置时写入避免覆盖。
            var pauseFromGroup = file.GroupId != null && lastGroup != null &&
                                 file.GroupId != lastGroup.Id && lastGroup.PauseAfterGroup;
            if (current != null && !startNew && pauseFromGroup && current.PauseAfter == PausePointKind.None)
            {
                current.PauseAfter = PausePointKind.AfterGroup;
                current.PauseMessage = lastGroup!.PauseMessage;
            }
            else if (current != null && !startNew && file.Settings.MediaType != lastMedia && current.PauseAfter == PausePointKind.None)
            {
                current.PauseAfter = PausePointKind.BeforeMediaChange;
            }
            else if (current != null && !startNew && file.Settings.PaperSource != lastTray && current.PauseAfter == PausePointKind.None)
            {
                current.PauseAfter = PausePointKind.BeforeTrayChange;
            }
            else if (current != null && !startNew && file.Settings.PaperSize != lastPaper && current.PauseAfter == PausePointKind.None)
            {
                current.PauseAfter = PausePointKind.BeforePaperChange;
            }

            if (startNew || current == null)
            {
                current = new PlannedPrintJob
                {
                    PrinterName = file.Settings.PrinterName,
                    Ticket = BuildTicket(file.Settings),
                    Priority = file.GroupId != null ? (project.Groups.FirstOrDefault(g => g.Id == file.GroupId)?.Priority ?? 0) : 0,
                    Status = PrintJobStatus.WaitingSubmit,
                };
                jobs.Add(current);
            }

            current.FileIds.Add(file.Id);
            current.EstimatedPages += EstimateOutputPages(file);
            current.EstimatedSheets = EstimateSheets(current.EstimatedPages, file.Settings);

            lastKey = key;
            lastPaper = file.Settings.PaperSize;
            lastTray = file.Settings.PaperSource;
            lastMedia = file.Settings.MediaType;
            lastGroup = file.GroupId != null ? project.Groups.FirstOrDefault(g => g.Id == file.GroupId) : null;
        }

        // 按打印顺序模式排序（PRD 20.3）
        SortJobs(jobs, project.OrderMode);
        return jobs;
    }

    private static ValidatedPrintTicket BuildTicket(FilePrintSettings s) => new()
    {
        IsValid = true,
        PaperSize = s.PaperSize,
        PaperSource = s.PaperSource,
        MediaType = s.MediaType,
        Duplex = s.Duplex,
        Color = s.Color,
        Orientation = s.Orientation,
        Copies = s.Copies,
        Collate = s.Collate,
        Dpi = s.Dpi,
        Quality = s.Quality,
    };

    /// <summary>估算文件输出页数（考虑页码范围与每张纸页数）</summary>
    private static int EstimateOutputPages(PrintFileItem file)
    {
        var pages = file.OriginalPageCount ?? 0;
        var selected = pages;
        try
        {
            var kind = PageRangeParser.ToKind(file.Settings.PageRange);
            if (kind == PageRangeKind.Custom || kind == PageRangeKind.Odd || kind == PageRangeKind.Even)
                selected = PageRangeParser.Parse(file.Settings.PageRange, pages).Count;
        }
        catch { /* 无效范围按全部页估算 */ }

        var pps = Math.Max(1, file.Settings.PagesPerSheet);
        var sheets = (int)Math.Ceiling(selected / (double)pps);
        file.OutputPageCount = sheets;
        return sheets;
    }

    /// <summary>估算纸张数（双面时每张纸两页）</summary>
    private static int EstimateSheets(int pages, FilePrintSettings s)
    {
        var duplex = s.Duplex is DuplexMode.TwoSidedLongEdge or DuplexMode.TwoSidedShortEdge;
        return duplex ? (int)Math.Ceiling(pages / 2.0) : pages;
    }

    private static void SortJobs(List<PlannedPrintJob> jobs, PrintOrderMode mode)
    {
        switch (mode)
        {
            case PrintOrderMode.ByPriority:
                jobs.Sort((a, b) => b.Priority.CompareTo(a.Priority));
                break;
            case PrintOrderMode.SmallJobFirst:
                jobs.Sort((a, b) => a.EstimatedPages.CompareTo(b.EstimatedPages));
                break;
            case PrintOrderMode.LargeJobFirst:
                jobs.Sort((a, b) => b.EstimatedPages.CompareTo(a.EstimatedPages));
                break;
            default:
                break; // 严格文件顺序 / 按打印机（提交层处理并行）
        }
    }

    public PrintCheckSummary BuildCheckSummary(BatchPrintProject project, IReadOnlyList<PlannedPrintJob> jobs)
    {
        var summary = new PrintCheckSummary
        {
            ProjectName = project.Name,
            FileCount = project.Files.Count(f => f.IsEnabled),
            FinalPageCount = project.Files.Where(f => f.IsEnabled).Sum(f => f.OutputPageCount ?? f.OriginalPageCount ?? 0),
            JobCount = jobs.Count,
            PrinterCount = jobs.Select(j => j.PrinterName).Distinct().Count(),
            EstimatedSheets = jobs.Sum(j => j.EstimatedSheets),
        };

        foreach (var g in jobs.GroupBy(j => j.PrinterName))
        {
            var first = g.First().Ticket;
            summary.Jobs.Add(new JobSummaryLine
            {
                PrinterName = g.Key,
                Pages = g.Sum(j => j.EstimatedPages),
                PaperSize = first.PaperSize,
                Mode = BuildModeLabel(first),
            });
        }

        foreach (var file in project.Files.Where(f => f.IsEnabled))
        {
            if (file.ProcessStatus == FileProcessStatus.ConvertFailed)
            {
                summary.ErrorCount++;
                summary.Errors.Add($"文件转换失败：{file.DisplayName}（{file.ErrorMessage}）");
            }
            else if (file.ProcessStatus == FileProcessStatus.SourceMissing)
            {
                summary.ErrorCount++;
                summary.Errors.Add($"源文件丢失：{file.DisplayName}");
            }
            else if (file.ProcessStatus == FileProcessStatus.HasWarning)
            {
                summary.WarningCount++;
                summary.Warnings.AddRange(file.Warnings.Select(w => $"{file.DisplayName}：{w.Message}"));
            }
        }

        // 校验打印机参数是否有效
        foreach (var job in jobs)
        {
            if (!job.Ticket.IsValid)
            {
                summary.ErrorCount++;
                summary.Errors.Add($"任务参数无效：{job.PrinterName}（{string.Join("、", job.Ticket.ConflictingParameters)}）");
            }
            else if (job.Ticket.AdjustedParameters.Count > 0)
            {
                summary.WarningCount++;
                summary.Warnings.Add($"打印机 {job.PrinterName} 已调整参数：{string.Join("、", job.Ticket.AdjustedParameters)}");
            }
        }

        if (string.IsNullOrEmpty(project.Name))
        {
            summary.WarningCount++;
            summary.Warnings.Add("任务未命名");
        }
        return summary;
    }

    private static string BuildModeLabel(ValidatedPrintTicket t)
    {
        var duplex = t.Duplex switch
        {
            DuplexMode.TwoSidedLongEdge => "双面长边",
            DuplexMode.TwoSidedShortEdge => "双面短边",
            DuplexMode.OneSided => "单面",
            _ => "默认",
        };
        var color = t.Color switch
        {
            ColorMode.Color => "彩色",
            ColorMode.Grayscale => "灰度",
            ColorMode.BlackWhite => "黑白",
            _ => "默认",
        };
        return $"{duplex}{color}";
    }
}
