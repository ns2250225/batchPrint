using System.Printing;
using BatchPrint.Core.Models;
using BatchPrint.Core.Services;
using CoreJobStatus = BatchPrint.Core.Enums.PrintJobStatus;
using Microsoft.Extensions.Logging;

namespace BatchPrint.Printing;

/// <summary>打印队列监控服务（PRD 28.8 / 21：状态轮询、暂停、恢复、取消）</summary>
public sealed class PrintQueueMonitor : IPrintQueueMonitor, IDisposable
{
    private readonly ILogger<PrintQueueMonitor> _logger;
    private readonly IPrinterDiscoveryService _discovery;
    private CancellationTokenSource? _cts;
    private Task? _loop;
    private readonly Dictionary<(string, int), PrintJobInfo> _last = new();

    public event EventHandler<QueueChangedEventArgs>? QueueChanged;

    public PrintQueueMonitor(ILogger<PrintQueueMonitor> logger, IPrinterDiscoveryService discovery)
    {
        _logger = logger;
        _discovery = discovery;
    }

    public Task StartAsync(CancellationToken ct = default)
    {
        if (_loop != null) return _loop;
        _cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _loop = Task.Run(() => MonitorLoopAsync(_cts.Token));
        return Task.CompletedTask;
    }

    private async Task MonitorLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                Poll();
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "轮询打印队列失败");
            }

            // 状态同步间隔（PRD 21.3）：正在打印 1 秒，等待 3 秒
            var anyActive = _last.Values.Any(j => j.Status is CoreJobStatus.Printing or CoreJobStatus.Submitted or CoreJobStatus.Paused);
            await Task.Delay(anyActive ? 1000 : 3000, ct).ConfigureAwait(false);
        }
    }

    private void Poll()
    {
        foreach (var printer in _discovery.GetPrinters())
        {
            try
            {
                using var server = new LocalPrintServer();
                using var queue = server.GetPrintQueue(printer.Name);
                queue.Refresh();
                var jobs = queue.GetPrintJobInfoCollection();
                foreach (var job in jobs)
                {
                    var info = Map(job, printer.Name);
                    var key = (printer.Name, job.JobIdentifier);
                    var changed = !_last.TryGetValue(key, out var old) || !Same(old, info);
                    _last[key] = info;
                    if (changed) QueueChanged?.Invoke(this, new QueueChangedEventArgs { PrinterName = printer.Name, Job = info });
                }
                // 清理已消失的 job（标记为队列完成，PRD 21.4）
                var currentKeys = queue.GetPrintJobInfoCollection().Select(j => (printer.Name, j.JobIdentifier)).ToHashSet();
                foreach (var key in _last.Keys.Where(k => k.Item1 == printer.Name && !currentKeys.Contains(k)).ToList())
                {
                    var gone = _last[key];
                    if (gone.Status is not (CoreJobStatus.QueueCompleted or CoreJobStatus.Cancelled or CoreJobStatus.Failed))
                    {
                        gone.Status = CoreJobStatus.QueueCompleted;
                        gone.IsCompleted = true;
                        gone.IsDeleted = true;
                        QueueChanged?.Invoke(this, new QueueChangedEventArgs { PrinterName = printer.Name, Job = gone });
                    }
                    _last.Remove(key);
                }
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "轮询打印机 {Printer} 失败", printer.Name);
            }
        }
    }

    private static bool Same(PrintJobInfo a, PrintJobInfo b)
        => a.Status == b.Status && a.PagesPrinted == b.PagesPrinted && a.IsPaused == b.IsPaused;

    private static PrintJobInfo Map(PrintSystemJobInfo job, string printerName)
    {
        var s = job.JobStatus; // System.Printing.PrintJobStatus 标志位
        var status = CoreJobStatus.Submitted;
        if (job.IsCompleted || job.IsPrinted || (s & System.Printing.PrintJobStatus.Completed) != 0) status = CoreJobStatus.QueueCompleted;
        else if (job.IsInError || job.IsBlocked || (s & (System.Printing.PrintJobStatus.Error | System.Printing.PrintJobStatus.Blocked)) != 0) status = CoreJobStatus.Failed;
        else if (job.IsDeleted || job.IsDeleting || (s & (System.Printing.PrintJobStatus.Deleted | System.Printing.PrintJobStatus.Deleting)) != 0) status = CoreJobStatus.Cancelled;
        else if (job.IsPaused || (s & System.Printing.PrintJobStatus.Paused) != 0) status = CoreJobStatus.Paused;
        else if (job.IsPrinting || (s & System.Printing.PrintJobStatus.Printing) != 0) status = CoreJobStatus.Printing;
        else if (job.IsSpooling || (s & System.Printing.PrintJobStatus.Spooling) != 0) status = CoreJobStatus.Submitting;
        else if (job.IsOffline || (s & System.Printing.PrintJobStatus.Offline) != 0) status = CoreJobStatus.NeedsUserAction;
        else if (job.IsPaperOut || job.IsUserInterventionRequired || (s & (System.Printing.PrintJobStatus.PaperOut | System.Printing.PrintJobStatus.UserIntervention)) != 0) status = CoreJobStatus.NeedsUserAction;

        return new PrintJobInfo
        {
            JobId = job.JobIdentifier,
            JobName = job.Name,
            PrinterName = printerName,
            Status = status,
            TotalPages = job.NumberOfPages,
            PagesPrinted = job.NumberOfPagesPrinted,
            SubmittedAt = job.TimeJobSubmitted,
            ErrorDescription = job.JobStatus.ToString(),
            IsPaused = job.IsPaused,
            IsCancelled = job.IsDeleted || job.IsDeleting,
            IsCompleted = job.IsCompleted || job.IsPrinted,
            IsFailed = job.IsInError || job.IsBlocked,
            IsDeleted = job.IsDeleted || job.IsDeleting,
            IsSpooling = job.IsSpooling,
            IsPrinting = job.IsPrinting,
            IsOffline = job.IsOffline,
            IsOutOfPaper = job.IsPaperOut,
            IsPaperJam = queueHasJam(job),
            IsTonerLow = queueTonerLow(job),
            DriverStatus = job.JobStatus.ToString(),
        };
    }

    private static bool queueHasJam(PrintSystemJobInfo job)
        => (job.HostingPrintQueue?.QueueStatus & PrintQueueStatus.PaperJam) != 0;

    private static bool queueTonerLow(PrintSystemJobInfo job)
        => (job.HostingPrintQueue?.QueueStatus & (PrintQueueStatus.TonerLow | PrintQueueStatus.NoToner)) != 0;

    public Task<PrintJobInfo?> GetJobAsync(string printerName, int jobId)
    {
        var key = (printerName, jobId);
        return Task.FromResult(_last.TryGetValue(key, out var info) ? info : null);
    }

    public Task PauseAsync(string printerName, int jobId) => DoJob(printerName, jobId, j => j.Pause());
    public Task ResumeAsync(string printerName, int jobId) => DoJob(printerName, jobId, j => j.Resume());
    public Task CancelAsync(string printerName, int jobId) => DoJob(printerName, jobId, j => j.Cancel());

    private static Task DoJob(string printerName, int jobId, Action<PrintSystemJobInfo> action)
    {
        return Task.Run(() =>
        {
            using var server = new LocalPrintServer();
            using var queue = server.GetPrintQueue(printerName);
            queue.Refresh();
            var job = queue.GetPrintJobInfoCollection().FirstOrDefault(j => j.JobIdentifier == jobId);
            if (job == null) throw new InvalidOperationException($"找不到任务 {jobId}");
            action(job);
            job.Commit();
        });
    }

    public void Dispose()
    {
        _cts?.Cancel();
        _cts?.Dispose();
    }
}
