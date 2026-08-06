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
                // 用 Win32 EnumJobs 枚举（System.Printing 的 GetPrintJobInfoCollection 在某些打印机上返回空）
                var jobs = SpoolerNative.EnumJobs(printer.Name);
                foreach (var job in jobs)
                {
                    var info = MapNative(job, printer.Name);
                    var key = (printer.Name, job.JobId);
                    var changed = !_last.TryGetValue(key, out var old) || !Same(old, info);
                    _last[key] = info;
                    if (changed) QueueChanged?.Invoke(this, new QueueChangedEventArgs { PrinterName = printer.Name, Job = info });
                }
                // 清理已消失的 job（标记为队列完成，PRD 21.4）
                var currentKeys = jobs.Select(j => (printer.Name, j.JobId)).ToHashSet();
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

    /// <summary>把 Win32 JOB_STATUS 位标志映射为应用任务状态</summary>
    private static PrintJobInfo MapNative(NativeJob nj, string printerName)
    {
        var s = nj.Status;
        var status = CoreJobStatus.Submitted;
        if ((s & (SpoolerNative.StatusComplete | SpoolerNative.StatusPrinted)) != 0) status = CoreJobStatus.QueueCompleted;
        else if ((s & (SpoolerNative.StatusError | SpoolerNative.StatusBlocked)) != 0) status = CoreJobStatus.Failed;
        else if ((s & (SpoolerNative.StatusDeleted | SpoolerNative.StatusDeleting)) != 0) status = CoreJobStatus.Cancelled;
        else if ((s & SpoolerNative.StatusPaused) != 0) status = CoreJobStatus.Paused;
        else if ((s & SpoolerNative.StatusPrinting) != 0) status = CoreJobStatus.Printing;
        else if ((s & SpoolerNative.StatusSpooling) != 0) status = CoreJobStatus.Submitting;
        else if ((s & (SpoolerNative.StatusOffline | SpoolerNative.StatusPaperOut | SpoolerNative.StatusUserIntervention)) != 0) status = CoreJobStatus.NeedsUserAction;

        return new PrintJobInfo
        {
            JobId = nj.JobId,
            JobName = nj.Document,
            PrinterName = printerName,
            Status = status,
            TotalPages = nj.TotalPages,
            PagesPrinted = nj.PagesPrinted,
            SubmittedAt = nj.Submitted,
            ErrorDescription = $"JOB_STATUS=0x{s:X}",
            IsPaused = (s & SpoolerNative.StatusPaused) != 0,
            IsCancelled = (s & (SpoolerNative.StatusDeleted | SpoolerNative.StatusDeleting)) != 0,
            IsCompleted = (s & (SpoolerNative.StatusComplete | SpoolerNative.StatusPrinted)) != 0,
            IsFailed = (s & (SpoolerNative.StatusError | SpoolerNative.StatusBlocked)) != 0,
            IsDeleted = (s & (SpoolerNative.StatusDeleted | SpoolerNative.StatusDeleting)) != 0,
            IsSpooling = (s & SpoolerNative.StatusSpooling) != 0,
            IsPrinting = (s & SpoolerNative.StatusPrinting) != 0,
            IsOffline = (s & SpoolerNative.StatusOffline) != 0,
            IsOutOfPaper = (s & SpoolerNative.StatusPaperOut) != 0,
            DriverStatus = $"0x{s:X}",
        };
    }

    private static bool Same(PrintJobInfo a, PrintJobInfo b)
        => a.Status == b.Status && a.PagesPrinted == b.PagesPrinted && a.IsPaused == b.IsPaused;


    public Task<PrintJobInfo?> GetJobAsync(string printerName, int jobId)
    {
        var key = (printerName, jobId);
        return Task.FromResult(_last.TryGetValue(key, out var info) ? info : null);
    }

    public Task PauseAsync(string printerName, int jobId) => DoJobControl(printerName, jobId, SpoolerNative.Pause);
    public Task ResumeAsync(string printerName, int jobId) => DoJobControl(printerName, jobId, SpoolerNative.Resume);
    public Task CancelAsync(string printerName, int jobId) => DoJobControl(printerName, jobId, SpoolerNative.Cancel);
    public Task DeleteAsync(string printerName, int jobId) => DoJobControl(printerName, jobId, SpoolerNative.Delete);

    /// <summary>暂停/恢复/取消通过 Win32 SetJob 实现（System.Printing 的 Pause/Resume/Cancel 不支持）</summary>
    private static Task DoJobControl(string printerName, int jobId, Action<string, int> action)
    {
        return Task.Run(() => action(printerName, jobId));
    }

    public void Dispose()
    {
        _cts?.Cancel();
        _cts?.Dispose();
    }
}
