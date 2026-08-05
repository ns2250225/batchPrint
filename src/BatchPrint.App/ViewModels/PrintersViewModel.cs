using System.Collections.ObjectModel;
using System.Windows;
using BatchPrint.Core.Models;
using BatchPrint.Core.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BatchPrint.App.ViewModels;

/// <summary>打印机管理（PRD 14：列表、状态、能力、驱动属性、测试页）</summary>
public sealed partial class PrintersViewModel : ObservableObject
{
    private readonly IPrinterDiscoveryService _discovery;
    private readonly IPrintCapabilityService _capability;
    private readonly ISettingsService _settings;

    public ObservableCollection<PrinterInfo> Printers { get; } = new();

    [ObservableProperty]
    private PrinterInfo? _selectedPrinter;

    [ObservableProperty]
    private PrinterCapabilities? _capabilities;

    [ObservableProperty]
    private string _statusText = "";

    public PrintersViewModel(
        IPrinterDiscoveryService discovery,
        IPrintCapabilityService capability,
        ISettingsService settings)
    {
        _discovery = discovery;
        _capability = capability;
        _settings = settings;
        _discovery.PrintersChanged += (_, _) => Application.Current.Dispatcher.InvokeAsync(RefreshCore);
    }

    public Task RefreshAsync()
    {
        RefreshCore();
        return Task.CompletedTask;
    }

    private void RefreshCore()
    {
        Printers.Clear();
        foreach (var p in _discovery.GetPrinters()) Printers.Add(p);
        if (SelectedPrinter == null) SelectedPrinter = Printers.FirstOrDefault();
        StatusText = $"{Printers.Count} 台打印机。打印机状态取决于打印机驱动和设备是否向 Windows 报告（PRD 14.2）。";
    }

    partial void OnSelectedPrinterChanged(PrinterInfo? value)
    {
        Capabilities = value == null ? null : _capability.GetCapabilities(value.Name);
    }

    [RelayCommand]
    private async Task RefreshCommandAsync()
    {
        await _discovery.RefreshAsync();
        RefreshCore();
    }

    [RelayCommand]
    private void SetAppDefault()
    {
        if (SelectedPrinter == null) return;
        var s = _settings.Get();
        s.DefaultPrinterName = SelectedPrinter.Name;
        s.UseWindowsDefaultPrinter = false;
        _settings.Save(s);
        StatusText = $"已将「{SelectedPrinter.Name}」设为应用默认打印机（PRD 14.4）";
    }

    [RelayCommand]
    private void OpenPreferences() => OpenWithCapability(_capability.OpenPrinterPreferences);
    [RelayCommand]
    private void OpenProperties() => OpenWithCapability(_capability.OpenDriverProperties);
    [RelayCommand]
    private void OpenQueue() => OpenWithCapability(_capability.OpenPrintQueue);
    [RelayCommand]
    private void PrintTestPage() => OpenWithCapability(_capability.PrintTestPage);

    private void OpenWithCapability(Action<string> action)
    {
        if (SelectedPrinter != null) action(SelectedPrinter.Name);
    }
}
