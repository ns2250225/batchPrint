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
