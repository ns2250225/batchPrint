using System.Collections.ObjectModel;
using System.Windows;
using BatchPrint.App.Services;
using BatchPrint.Core.Models;
using BatchPrint.Core.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BatchPrint.App.ViewModels;

/// <summary>打印队列（PRD 21：分类视图、暂停/恢复/取消、重试）</summary>
public sealed partial class QueueViewModel : ObservableObject
{
    private readonly IPrintQueueMonitor _monitor;
    private readonly IPrinterDiscoveryService _discovery;
    private readonly PrintSessionService _session;

    public ObservableCollection<QueueItem> Jobs { get; } = new();

    [ObservableProperty]
    private QueueItem? _selectedJob;

    [ObservableProperty]
    private string _statusLine = "正在监控打印队列…";

    public QueueViewModel(IPrintQueueMonitor monitor, IPrinterDiscoveryService discovery, PrintSessionService session)
    {
        _monitor = monitor;
        _discovery = discovery;
        _session = session;
        _monitor.QueueChanged += OnQueueChanged;
        _session.ProgressChanged += (_, e) =>
        {
            Application.Current.Dispatcher.InvokeAsync(() => StatusLine = e.Message);
        };
    }

    private void OnQueueChanged(object? sender, QueueChangedEventArgs e)
    {
        Application.Current.Dispatcher.InvokeAsync(() =>
        {
            var existing = Jobs.FirstOrDefault(j => j.PrinterName == e.PrinterName && j.JobId == e.Job.JobId);
            // 任务已从打印队列删除（清除/重命名后消失）：从列表移除，不再重新加入
            if (e.Job.IsDeleted)
            {
                if (existing != null) Jobs.Remove(existing);
                return;
            }
            if (existing == null)
            {
                Jobs.Add(new QueueItem(e.Job));
            }
            else
            {
                existing.Update(e.Job);
            }
            StatusLine = $"监控中：{Jobs.Count} 个任务（1 秒轮询，PRD 21.3）";
        });
    }

    public async Task StartAsync()
    {
        await _monitor.StartAsync();
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        await _discovery.RefreshAsync();
        await _monitor.StartAsync();
    }

    [RelayCommand]
    private async Task PauseAsync()
    {
        if (SelectedJob == null) return;
        try { await _monitor.PauseAsync(SelectedJob.PrinterName, SelectedJob.JobId); }
        catch (Exception ex) { MessageBox.Show(ex.Message, "暂停失败"); }
    }

    [RelayCommand]
    private async Task ResumeAsync()
    {
        if (SelectedJob == null) return;
        try { await _monitor.ResumeAsync(SelectedJob.PrinterName, SelectedJob.JobId); }
        catch (Exception ex) { MessageBox.Show(ex.Message, "恢复失败"); }
    }

    [RelayCommand]
    private async Task CancelAsync()
    {
        if (SelectedJob == null) return;
        var r = MessageBox.Show($"确定取消任务「{SelectedJob.JobName}」？", "取消打印",
            MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (r != MessageBoxResult.Yes) return;
        try { await _monitor.CancelAsync(SelectedJob.PrinterName, SelectedJob.JobId); }
        catch (Exception ex) { MessageBox.Show(ex.Message, "取消失败"); }
    }

    [RelayCommand]
    private void OpenQueue() => _discovery.GetPrinter(SelectedJob?.PrinterName ?? string.Empty);

    /// <summary>清除队列中所有已完成/已取消/失败的任务（Win32 SetJob JOB_CONTROL_DELETE）</summary>
    [RelayCommand]
    private async Task ClearCompletedAsync()
    {
        var done = Jobs.Where(j => j.IsFinished).ToList();
        if (done.Count == 0)
        {
            MessageBox.Show("没有可清除的已完成任务", "清除已完成", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var r = MessageBox.Show($"确定清除 {done.Count} 个已完成/已取消/失败的任务？",
            "清除已完成", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (r != MessageBoxResult.Yes) return;

        var ok = 0;
        var errors = new List<string>();
        foreach (var job in done)
        {
            try
            {
                await _monitor.DeleteAsync(job.PrinterName, job.JobId);
                ok++;
                Jobs.Remove(job);
            }
            catch (Exception ex)
            {
                errors.Add($"#{job.JobId}（{job.PrinterName}）：{ex.Message}");
            }
        }
        StatusLine = ok > 0 ? $"已清除 {ok} 个已完成任务" : "没有任务被清除";
        if (errors.Count > 0)
        {
            MessageBox.Show("以下任务清除失败：\n" + string.Join("\n", errors),
                "清除已完成", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}

/// <summary>队列项（含可通知的展示包装）</summary>
public sealed class QueueItem : ObservableObject
{
    private readonly PrintJobInfo _inner;

    public QueueItem(PrintJobInfo info)
    {
        _inner = info;
    }

    public int JobId => _inner.JobId;
    public string JobName => _inner.JobName;
    public string PrinterName => _inner.PrinterName;
    public int TotalPages => _inner.TotalPages;
    public int PagesPrinted => _inner.PagesPrinted;
    public int Copies => _inner.Copies;

    public string StatusText => _inner.Status switch
    {
        BatchPrint.Core.Enums.PrintJobStatus.Printing => "正在打印",
        BatchPrint.Core.Enums.PrintJobStatus.Paused => "已暂停",
        BatchPrint.Core.Enums.PrintJobStatus.QueueCompleted => "已完成",
        BatchPrint.Core.Enums.PrintJobStatus.Failed => "失败",
        BatchPrint.Core.Enums.PrintJobStatus.Cancelled => "已取消",
        BatchPrint.Core.Enums.PrintJobStatus.Submitted => "已提交",
        BatchPrint.Core.Enums.PrintJobStatus.Submitting => "正在提交",
        BatchPrint.Core.Enums.PrintJobStatus.NeedsUserAction => "需要用户处理",
        _ => "等待",
    };

    /// <summary>终态任务（已完成/已取消/失败），可被"清除已完成"删除</summary>
    public bool IsFinished => _inner.Status is
        BatchPrint.Core.Enums.PrintJobStatus.QueueCompleted
        or BatchPrint.Core.Enums.PrintJobStatus.Cancelled
        or BatchPrint.Core.Enums.PrintJobStatus.Failed;

    public string ProgressText => TotalPages > 0 ? $"{PagesPrinted}/{TotalPages}" : "--";

    public void Update(PrintJobInfo info)
    {
        if (_inner.Status == info.Status && _inner.PagesPrinted == info.PagesPrinted) return;
        _inner.Status = info.Status;
        _inner.PagesPrinted = info.PagesPrinted;
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(ProgressText));
    }
}
