using System.Windows;
using BatchPrint.App.Services;
using BatchPrint.Core.Enums;
using BatchPrint.Core.Models;
using BatchPrint.Core.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;

namespace BatchPrint.App.ViewModels;

/// <summary>设置（PRD 25.1 / 16.3 / 24.4 / 34）</summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly ISettingsService _settings;
    private readonly ICacheService _cache;
    private readonly IEnvironmentService _environment;
    private readonly IPrinterDiscoveryService _discovery;
    private readonly IFileImportService _import;

    public IReadOnlyList<ConversionMode> ConversionModes { get; } = Enum.GetValues<ConversionMode>();
    public IReadOnlyList<PrintOrderMode> OrderModes { get; } = Enum.GetValues<PrintOrderMode>();
    public IReadOnlyList<PdfPrintMode> PdfPrintModes { get; } = Enum.GetValues<PdfPrintMode>();
    public IReadOnlyList<PrinterInfo> Printers => _discovery.GetPrinters();

    [ObservableProperty] private ConversionMode _conversionMode;
    [ObservableProperty] private PrintOrderMode _printOrderMode;
    [ObservableProperty] private PdfPrintMode _pdfPrintMode;
    [ObservableProperty] private bool _autoRetry;
    [ObservableProperty] private string _defaultPrinter = "";
    [ObservableProperty] private bool _useWindowsDefault;
    [ObservableProperty] private int _maxConcurrentConversions;
    [ObservableProperty] private int _cacheRetentionDays;
    [ObservableProperty] private bool _cleanTempOnExit;
    [ObservableProperty] private string _libreOfficePath = "";
    [ObservableProperty] private string _statusText = "";

    public SettingsViewModel(
        ISettingsService settings,
        ICacheService cache,
        IEnvironmentService environment,
        IPrinterDiscoveryService discovery,
        IFileImportService import)
    {
        _settings = settings;
        _cache = cache;
        _environment = environment;
        _discovery = discovery;
        _import = import;
        Load();
    }

    private void Load()
    {
        var s = _settings.Get();
        ConversionMode = s.ConversionMode;
        PrintOrderMode = s.PrintOrderMode;
        PdfPrintMode = s.PdfPrintMode;
        AutoRetry = s.AutoRetry;
        DefaultPrinter = s.DefaultPrinterName;
        UseWindowsDefault = s.UseWindowsDefaultPrinter;
        MaxConcurrentConversions = s.MaxConcurrentConversions;
        CacheRetentionDays = s.CacheRetentionDays;
        CleanTempOnExit = s.CleanTempOnExit;
        LibreOfficePath = s.LibreOfficePath ?? "";
    }

    [RelayCommand]
    private void Save()
    {
        var s = _settings.Get();
        s.ConversionMode = ConversionMode;
        s.PrintOrderMode = PrintOrderMode;
        s.PdfPrintMode = PdfPrintMode;
        s.AutoRetry = AutoRetry;
        s.DefaultPrinterName = DefaultPrinter;
        s.UseWindowsDefaultPrinter = UseWindowsDefault;
        s.MaxConcurrentConversions = Math.Clamp(MaxConcurrentConversions, 1, 8);
        s.CacheRetentionDays = Math.Clamp(CacheRetentionDays, 1, 90);
        s.CleanTempOnExit = CleanTempOnExit;
        s.LibreOfficePath = string.IsNullOrWhiteSpace(LibreOfficePath) ? null : LibreOfficePath;
        _settings.Save(s);
        StatusText = "设置已保存";
    }

    [RelayCommand]
    private void BrowseLibreOffice()
    {
        var dlg = new OpenFileDialog
        {
            Title = "选择 soffice.exe",
            Filter = "soffice.exe|soffice.exe|所有文件|*.*",
            InitialDirectory = @"C:\Program Files\LibreOffice\program",
        };
        if (dlg.ShowDialog() == true) LibreOfficePath = dlg.FileName;
    }

    [RelayCommand]
    private void CleanCaches()
    {
        _cache.CleanupTemp();
        _cache.CleanupExpiredCache(0);
        StatusText = "临时文件与缓存已清理";
    }

    [RelayCommand]
    private void DetectEnvironment()
    {
        var e = _environment.Detect();
        StatusText = $"Word：{(e.WordInstalled ? "✓" : "✗")} Excel：{(e.ExcelInstalled ? "✓" : "✗")} PPT：{(e.PowerPointInstalled ? "✓" : "✗")} LibreOffice：{(e.LibreOfficeInstalled ? e.LibreOfficePath : "未安装")} 打印服务：{(e.PrintSpoolerRunning ? "正常" : "未运行")}";
    }
}
