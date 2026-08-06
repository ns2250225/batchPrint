using BatchPrint.Core.Enums;
using BatchPrint.Core.Models;
using BatchPrint.Core.Services;
using Microsoft.Extensions.Logging;

namespace BatchPrint.App.Services;

/// <summary>
/// 批量打印会话编排（PRD 20 一键打印 / 21 队列 / 22 失败重试 / 18 规划）
/// 流程：规划 → 验证 → 检查摘要 → 按打印顺序提交（多打印机并行）→ 记录 Job ID → 监控 → 自动重试
/// </summary>
public sealed class PrintSessionService : IAsyncDisposable
{
    private readonly ILogger<PrintSessionService> _logger;
    private readonly IPrintPlanningService _planner;
    private readonly IPrintCapabilityService _capability;
    private readonly IPrintSubmissionService _submission;
    private readonly IPrintQueueMonitor _monitor;
    private readonly ISettingsService _settings;

    private CancellationTokenSource? _cts;
    private Task? _runTask;

    public event EventHandler<PrintProgressEventArgs>? ProgressChanged;

    public PrintSessionService(
        ILogger<PrintSessionService> logger,
        IPrintPlanningService planner,
        IPrintCapabilityService capability,
        IPrintSubmissionService submission,
        IPrintQueueMonitor monitor,
        ISettingsService settings)
    {
        _logger = logger;
        _planner = planner;
        _capability = capability;
        _submission = submission;
        _monitor = monitor;
        _settings = settings;
        _monitor.QueueChanged += OnQueueChanged;
    }

    /// <summary>执行打印前检查（PRD 19 / 20.1），返回摘要。不打印。</summary>
    public PrintCheckSummary RunPreflight(BatchPrintProject project)
    {
        var jobs = _planner.Plan(project);
        // 参数验证（PRD 19.1）
        foreach (var job in jobs)
        {
            if (string.IsNullOrEmpty(job.PrinterName)) continue;
            var ticket = _capability.ValidateAndBuildTicket(job.PrinterName, ToSettings(job));
            job.Ticket.IsValid = ticket.IsValid;
            job.Ticket.AdjustedParameters = ticket.AdjustedParameters;
            job.Ticket.ConflictingParameters = ticket.ConflictingParameters;
            // 应用校验后的降级参数（PRD 19.2）：否则提交时仍使用原始值，驱动会拒绝不支持的纸张
            job.Ticket.PaperSize = ticket.PaperSize;
            job.Ticket.PaperSource = ticket.PaperSource;
            job.Ticket.MediaType = ticket.MediaType;
            job.Ticket.Duplex = ticket.Duplex;
            job.Ticket.Color = ticket.Color;
            job.Ticket.Orientation = ticket.Orientation;
            job.Ticket.Copies = ticket.Copies;
            job.Ticket.Collate = ticket.Collate;
            job.Ticket.Dpi = ticket.Dpi;
            job.Ticket.Quality = ticket.Quality;
        }
        var summary = _planner.BuildCheckSummary(project, jobs);
        project.PlannedJobs = jobs.ToList();
        return summary;
    }

    private static FilePrintSettings ToSettings(PlannedPrintJob job)
    {
        var s = new FilePrintSettings
        {
            PrinterName = job.PrinterName,
            PaperSize = job.Ticket.PaperSize,
            PaperSource = job.Ticket.PaperSource,
            MediaType = job.Ticket.MediaType,
            Duplex = job.Ticket.Duplex,
            Color = job.Ticket.Color,
            Orientation = job.Ticket.Orientation,
            Copies = job.Ticket.Copies,
            Collate = job.Ticket.Collate,
            Dpi = job.Ticket.Dpi,
            Quality = job.Ticket.Quality,
        };
        return s;
    }

    /// <summary>开始一键批量打印（PRD 20）。preflight 已校验。</summary>
    public Task StartPrintAsync(BatchPrintProject project)
    {
        if (_runTask is { IsCompleted: false })
            throw new InvalidOperationException("已有打印任务正在执行");
        _cts = new CancellationTokenSource();
        _runTask = RunAsync(project, _cts.Token);
        return _runTask;
    }

    private async Task RunAsync(BatchPrintProject project, CancellationToken ct)
    {
        var settings = _settings.Get();
        project.Status = BatchProjectStatus.Printing;
        ProgressChanged?.Invoke(this, new PrintProgressEventArgs { Message = "开始提交打印任务", Status = PrintJobStatus.Submitting });

        var jobs = project.PlannedJobs.ToList();
        if (jobs.Count == 0)
        {
            // 未规划则现场规划
            jobs = _planner.Plan(project).ToList();
            project.PlannedJobs = jobs;
        }

        // 按打印机分组并行（PRD 20.3：不同打印机并行，同一打印机按文件顺序）
        var printerGroups = jobs.GroupBy(j => j.PrinterName).ToList();
        var tasks = new List<Task>();
        foreach (var group in printerGroups)
        {
            tasks.Add(SubmitSequenceAsync(group.ToList(), project, ct));
        }
        await Task.WhenAll(tasks).ConfigureAwait(false);

        var failed = jobs.Count(j => j.Status == PrintJobStatus.Failed);
        var cancelled = jobs.Count(j => j.Status == PrintJobStatus.Cancelled);
        project.Status = failed == 0 && cancelled == 0
            ? BatchProjectStatus.AllCompleted
            : failed == jobs.Count ? BatchProjectStatus.HasError : BatchProjectStatus.PartiallyCompleted;
        ProgressChanged?.Invoke(this, new PrintProgressEventArgs
        {
            Message = failed > 0 ? $"打印结束，{failed} 个任务失败" : "全部任务已提交至打印队列",
            Status = project.Status == BatchProjectStatus.AllCompleted ? PrintJobStatus.QueueCompleted : PrintJobStatus.Failed,
        });
    }

    private async Task SubmitSequenceAsync(List<PlannedPrintJob> jobs, BatchPrintProject project, CancellationToken ct)
    {
        foreach (var job in jobs)
        {
            if (ct.IsCancellationRequested)
            {
                job.Status = PrintJobStatus.Cancelled;
                continue;
            }

            // 暂停点（PRD 20.4）
            if (job.PauseAfter != PausePointKind.None)
            {
                ProgressChanged?.Invoke(this, new PrintProgressEventArgs
                {
                    Job = job,
                    Message = job.PauseMessage ?? "任务分组完成，请准备后续纸张后继续",
                    Status = PrintJobStatus.Paused,
                    Pause = true,
                });
                // 等待用户点击继续
                var tcs = new TaskCompletionSource();
                lock (_resumeLock) _resumeHandlers[job.Id] = tcs;
                try
                {
                    await tcs.Task.ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    job.Status = PrintJobStatus.Cancelled;
                    continue;
                }
            }

            var attempt = 0;
            var delays = settingsDelays;
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    job.Status = PrintJobStatus.Submitting;
                    ProgressChanged?.Invoke(this, new PrintProgressEventArgs { Job = job, Message = $"提交任务：{job.PrinterName}", Status = PrintJobStatus.Submitting });
                    var files = project.Files.Where(f => job.FileIds.Contains(f.Id)).OrderBy(f => f.Order).ToList();
                    var jobId = await _submission.SubmitAsync(job, files, ct).ConfigureAwait(false);
                    job.WindowsJobId = jobId;
                    job.Status = PrintJobStatus.Submitted;
                    job.SubmittedAt = DateTimeOffset.Now;
                    ProgressChanged?.Invoke(this, new PrintProgressEventArgs { Job = job, Message = $"已提交（Windows Job ID: {jobId}）", Status = PrintJobStatus.Submitted });
                    break;
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    attempt++;
                    job.RetryCount = attempt;
                    if (_settings.Get().AutoRetry && attempt <= delays.Count)
                    {
                        var delay = delays[attempt - 1];
                        _logger.LogWarning(ex, "提交失败，{Delay} 秒后自动重试（第 {Attempt} 次）", delay, attempt);
                        ProgressChanged?.Invoke(this, new PrintProgressEventArgs
                        {
                            Job = job,
                            Message = $"提交失败（{ex.Message}），{delay} 秒后自动重试",
                            Status = PrintJobStatus.Failed,
                        });
                        await Task.Delay(TimeSpan.FromSeconds(delay), ct).ConfigureAwait(false);
                        continue;
                    }
                    job.Status = PrintJobStatus.Failed;
                    job.ErrorMessage = ex.Message;
                    _logger.LogError(ex, "打印任务提交最终失败：{Printer}", job.PrinterName);
                    ProgressChanged?.Invoke(this, new PrintProgressEventArgs { Job = job, Message = $"提交失败：{ex.Message}", Status = PrintJobStatus.Failed });
                    break;
                }
            }
        }
    }

    private readonly List<int> settingsDelays = new() { 5, 15, 60 };
    private readonly Dictionary<Guid, TaskCompletionSource> _resumeHandlers = new();
    private readonly object _resumeLock = new();

    /// <summary>继续被暂停的打印流程（PRD 20.4）</summary>
    public void Resume(Guid? jobId = null)
    {
        List<KeyValuePair<Guid, TaskCompletionSource>> pending;
        lock (_resumeLock)
        {
            if (jobId != null && _resumeHandlers.TryGetValue(jobId.Value, out var tcs))
            {
                _resumeHandlers.Remove(jobId.Value);
                tcs.TrySetResult();
                return;
            }
            pending = _resumeHandlers.ToList();
            _resumeHandlers.Clear();
        }
        foreach (var kv in pending) kv.Value.TrySetResult();
    }

    /// <summary>暂停/取消整个批量打印</summary>
    public void Cancel()
    {
        _cts?.Cancel();
        List<KeyValuePair<Guid, TaskCompletionSource>> pending;
        lock (_resumeLock)
        {
            pending = _resumeHandlers.ToList();
            _resumeHandlers.Clear();
        }
        foreach (var kv in pending) kv.Value.TrySetCanceled();
    }

    private void OnQueueChanged(object? sender, QueueChangedEventArgs e)
    {
        ProgressChanged?.Invoke(this, new PrintProgressEventArgs
        {
            Job = new PlannedPrintJob { WindowsJobId = e.Job.JobId, PrinterName = e.Job.PrinterName, Status = e.Job.Status },
            Message = $"队列更新：{e.Job.JobName} → {e.Job.Status}",
            Status = e.Job.Status,
        });
    }

    public async ValueTask DisposeAsync()
    {
        _monitor.QueueChanged -= OnQueueChanged;
        if (_cts != null)
        {
            _cts.Cancel();
            if (_runTask != null)
            {
                try { await _runTask.ConfigureAwait(false); } catch { }
            }
            _cts.Dispose();
        }
    }
}

public sealed class PrintProgressEventArgs : EventArgs
{
    public PlannedPrintJob? Job { get; init; }
    public string Message { get; init; } = string.Empty;
    public PrintJobStatus Status { get; init; }
    public bool Pause { get; init; }
}
