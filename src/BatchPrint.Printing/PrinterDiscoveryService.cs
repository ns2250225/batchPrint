using System.Printing;
using BatchPrint.Core.Enums;
using BatchPrint.Core.Models;
using BatchPrint.Core.Services;
using Microsoft.Extensions.Logging;

namespace BatchPrint.Printing;

/// <summary>打印机发现服务（PRD 28.4 / 14）</summary>
public sealed class PrinterDiscoveryService : IPrinterDiscoveryService, IDisposable
{
    private readonly ILogger<PrinterDiscoveryService> _logger;
    private LocalPrintServer? _server;
    private readonly List<PrinterInfo> _cache = new();
    private readonly object _lock = new();

    public event EventHandler? PrintersChanged;

    public PrinterDiscoveryService(ILogger<PrinterDiscoveryService> logger)
    {
        _logger = logger;
        try
        {
            _server = new LocalPrintServer();
            RefreshCore();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "初始化打印服务器失败");
        }
    }

    private void RefreshCore()
    {
        lock (_lock)
        {
            _cache.Clear();
            if (_server == null) return;
            var defaultName = _server.DefaultPrintQueue?.FullName ?? string.Empty;
            foreach (var q in _server.GetPrintQueues())
            {
                try
                {
                    q.Refresh();
                    var info = new PrinterInfo
                    {
                        Name = q.FullName,
                        IsDefault = string.Equals(q.FullName, defaultName, StringComparison.OrdinalIgnoreCase),
                        IsOffline = q.IsOffline || (q.QueueStatus & PrintQueueStatus.Offline) != 0,
                        IsShared = q.IsShared,
                        DriverName = q.QueueDriver?.Name,
                        PortName = q.QueuePort?.Name,
                        Status = MapStatus(q),
                    };
                    info.StatusLabel = ToStatusLabel(info.Status);
                    info.SupportsColor = GetSupportsColor(q);
                    info.SupportsDuplex = GetSupportsDuplex(q);
                    _cache.Add(info);
                }
                catch (Exception ex)
                {
                    _logger.LogDebug(ex, "读取打印机 {Printer} 失败", q.FullName);
                }
            }
            _cache.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        }
    }

    private static bool GetSupportsColor(PrintQueue q)
    {
        try
        {
            var caps = q.GetPrintCapabilities();
            return caps?.OutputColorCapability is { Count: > 0 } c && c.Any(x => x == OutputColor.Color);
        }
        catch { return true; }
    }

    private static bool GetSupportsDuplex(PrintQueue q)
    {
        try
        {
            var caps = q.GetPrintCapabilities();
            return caps?.DuplexingCapability is { Count: > 0 } d && d.Any(x => x is Duplexing.TwoSidedLongEdge or Duplexing.TwoSidedShortEdge);
        }
        catch { return false; }
    }

    public IReadOnlyList<PrinterInfo> GetPrinters()
    {
        lock (_lock) return _cache.ToList();
    }

    public PrinterInfo? GetDefaultPrinter()
    {
        lock (_lock) return _cache.FirstOrDefault(p => p.IsDefault) ?? _cache.FirstOrDefault();
    }

    public PrinterInfo? GetPrinter(string name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        lock (_lock) return _cache.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    }

    public PrinterStatus GetStatus(string printerName)
    {
        var info = GetPrinter(printerName);
        return info?.Status ?? PrinterStatus.Unknown;
    }

    public bool IsSpoolerRunning()
    {
        try
        {
            using var s = new LocalPrintServer();
            return true;
        }
        catch { return false; }
    }

    public Task RefreshAsync()
    {
        RefreshCore();
        PrintersChanged?.Invoke(this, EventArgs.Empty);
        return Task.CompletedTask;
    }

    private static PrinterStatus MapStatus(PrintQueue q)
    {
        var s = q.QueueStatus;
        if (q.IsOffline || (s & PrintQueueStatus.Offline) != 0) return PrinterStatus.Offline;
        if (q.IsPaperJammed || (s & PrintQueueStatus.PaperJam) != 0) return PrinterStatus.PaperJam;
        if (q.IsOutOfPaper || (s & PrintQueueStatus.PaperOut) != 0 || (s & PrintQueueStatus.PaperProblem) != 0) return PrinterStatus.OutOfPaper;
        if (q.IsTonerLow || (s & (PrintQueueStatus.TonerLow | PrintQueueStatus.NoToner)) != 0) return PrinterStatus.TonerLow;
        if (q.IsDoorOpened || (s & PrintQueueStatus.DoorOpen) != 0) return PrinterStatus.CoverOpen;
        if (q.NeedUserIntervention || (s & PrintQueueStatus.UserIntervention) != 0) return PrinterStatus.NeedsUserAction;
        if (q.IsPaused || (s & PrintQueueStatus.Paused) != 0) return PrinterStatus.Paused;
        if (q.IsPrinting || (s & PrintQueueStatus.Printing) != 0) return PrinterStatus.Printing;
        if (q.IsInError || (s & PrintQueueStatus.Error) != 0) return PrinterStatus.Error;
        if (q.IsProcessing || (s & PrintQueueStatus.Processing) != 0) return PrinterStatus.Printing;
        if (q.IsNotAvailable || (s & PrintQueueStatus.NotAvailable) != 0) return PrinterStatus.Unknown;
        return PrinterStatus.Ready;
    }

    private static string ToStatusLabel(PrinterStatus s) => s switch
    {
        PrinterStatus.Ready => "就绪",
        PrinterStatus.Offline => "离线",
        PrinterStatus.Paused => "已暂停",
        PrinterStatus.Printing => "正在打印",
        PrinterStatus.OutOfPaper => "缺纸",
        PrinterStatus.PaperJam => "卡纸",
        PrinterStatus.TrayEmpty => "纸盒为空",
        PrinterStatus.TonerLow => "碳粉/墨水不足",
        PrinterStatus.CoverOpen => "盖板打开",
        PrinterStatus.NeedsUserAction => "需要用户干预",
        PrinterStatus.Error => "错误",
        _ => "状态未知",
    };

    public void Dispose()
    {
        _server?.Dispose();
        _server = null;
    }
}
