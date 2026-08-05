using System.Collections.ObjectModel;
using System.Windows;
using BatchPrint.App.Services;
using BatchPrint.Core.Models;
using BatchPrint.Core.Services;
using BatchPrint.Core.Templates;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;

namespace BatchPrint.App.ViewModels;

/// <summary>首页（PRD 10：新建任务、环境状态、最近任务、打印机状态、快速模板）</summary>
public sealed partial class HomeViewModel : ObservableObject
{
    private readonly IFileImportService _import;
    private readonly IPrinterDiscoveryService _discovery;
    private readonly IHistoryService _history;
    private readonly ITemplateService _templates;
    private readonly IEnvironmentService _environment;
    private readonly WorkspaceViewModel _workspace;

    /// <summary>请求切换到工作台（由 MainViewModel 订阅，避免循环依赖）</summary>
    public event Action? OpenWorkspaceRequested;

    public ObservableCollection<PrinterInfo> Printers { get; } = new();
    public ObservableCollection<HistoryEntry> RecentTasks { get; } = new();
    public ObservableCollection<PrintTemplate> QuickTemplates { get; } = new();

    [ObservableProperty]
    private EnvironmentStatus? _environmentStatus;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string _statusMessage = "拖拽文件到此处，或点击按钮添加文件";

    public HomeViewModel(
        IFileImportService import,
        IPrinterDiscoveryService discovery,
        IHistoryService history,
        ITemplateService templates,
        IEnvironmentService environment,
        WorkspaceViewModel workspace)
    {
        _import = import;
        _discovery = discovery;
        _history = history;
        _templates = templates;
        _environment = environment;
        _workspace = workspace;
        foreach (var t in _templates.GetBuiltInTemplates().Take(4)) QuickTemplates.Add(t);
    }

    public async Task RefreshAsync()
    {
        EnvironmentStatus = await Task.Run(() => _environment.Detect());
        RefreshPrinters();
        RefreshHistory();
    }

    private void RefreshPrinters()
    {
        Printers.Clear();
        foreach (var p in _discovery.GetPrinters()) Printers.Add(p);
    }

    private void RefreshHistory()
    {
        RecentTasks.Clear();
        foreach (var h in _history.GetHistory(6)) RecentTasks.Add(h);
    }

    [RelayCommand]
    private async Task AddFilesAsync()
    {
        var dlg = new OpenFileDialog
        {
            Title = "选择要打印的文件",
            Multiselect = true,
            Filter = "支持的文件|*.pdf;*.doc;*.docx;*.rtf;*.xls;*.xlsx;*.xlsm;*.csv;*.ppt;*.pptx;*.pps;*.ppsx;*.jpg;*.jpeg;*.png;*.webp;*.bmp;*.gif;*.tif;*.tiff;*.heic;*.txt;*.log;*.md|所有文件|*.*",
        };
        if (dlg.ShowDialog() == true)
        {
            await ImportAndOpenAsync(dlg.FileNames);
        }
    }

    [RelayCommand]
    private async Task AddFolderAsync()
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "选择文件夹",
            Multiselect = false,
        };
        if (dlg.ShowDialog() == true)
        {
            await ImportAndOpenAsync(new[] { dlg.FolderName });
        }
    }

    /// <summary>从外部拖入文件</summary>
    public async Task ImportAndOpenAsync(IEnumerable<string> paths)
    {
        IsBusy = true;
        StatusMessage = "正在导入文件…";
        try
        {
            var items = await _import.ImportFilesAsync(paths, includeSubFolders: true);
            if (items.Count == 0)
            {
                StatusMessage = "没有可导入的文件（不支持的格式）";
                MessageBox.Show("没有可导入的文件。支持的格式：PDF、Word、Excel、PowerPoint、图片、TXT。",
                    "批量打印助手", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            _workspace.LoadFiles(items);
            OpenWorkspaceRequested?.Invoke();
            StatusMessage = $"已导入 {items.Count} 个文件";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void OpenHistory(HistoryEntry? entry)
    {
        if (entry == null) return;
        var project = _history.LoadProject(entry.ProjectId);
        if (project != null)
        {
            _workspace.LoadProject(project);
            OpenWorkspaceRequested?.Invoke();
        }
    }

    [RelayCommand]
    private void ApplyTemplate(PrintTemplate? template)
    {
        if (template == null) return;
        _workspace.ApplyTemplate(template);
        OpenWorkspaceRequested?.Invoke();
    }

    [RelayCommand]
    private async Task RefreshPrintersAsync()
    {
        await _discovery.RefreshAsync();
        RefreshPrinters();
        StatusMessage = "打印机列表已刷新";
    }
}
