using System.Collections.ObjectModel;
using System.Windows;
using BatchPrint.Core.Enums;
using BatchPrint.Core.Models;
using BatchPrint.Core.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BatchPrint.App.ViewModels;

/// <summary>参数模板（PRD 23：内置 + 自定义 + 智能规则）</summary>
public sealed partial class TemplatesViewModel : ObservableObject
{
    private readonly ITemplateService _service;
    private readonly IPrinterDiscoveryService _discovery;
    private readonly WorkspaceViewModel _workspace;

    public ObservableCollection<PrintTemplate> Templates { get; } = new();

    [ObservableProperty]
    private PrintTemplate? _selectedTemplate;

    [ObservableProperty]
    private string _newName = "新模板";

    [ObservableProperty]
    private string _newRule = "";

    public IReadOnlyList<DocumentType?> TypeOptions { get; } = new DocumentType?[] { null, DocumentType.Word, DocumentType.Excel, DocumentType.PowerPoint, DocumentType.Pdf, DocumentType.Image, DocumentType.Text };
    public IReadOnlyList<PrinterInfo> Printers => _discovery.GetPrinters();

    public TemplatesViewModel(ITemplateService service, IPrinterDiscoveryService discovery, WorkspaceViewModel workspace)
    {
        _service = service;
        _discovery = discovery;
        _workspace = workspace;
        Refresh();
    }

    public void Refresh()
    {
        Templates.Clear();
        foreach (var t in _service.GetTemplates()) Templates.Add(t);
    }

    [RelayCommand]
    private void SaveAsNew()
    {
        if (string.IsNullOrWhiteSpace(NewName))
        {
            MessageBox.Show("请输入模板名称", "参数模板");
            return;
        }
        var template = new PrintTemplate
        {
            Name = NewName,
            MatchRule = string.IsNullOrWhiteSpace(NewRule) ? null : NewRule,
            Settings = _workspace.SelectedFile?.Settings.Clone() ?? new FilePrintSettings(),
            TargetPrinter = _workspace.SelectedFile?.Settings.PrinterName,
            TargetDocumentType = _workspace.SelectedFile?.DocumentType,
        };
        _service.Save(template);
        Refresh();
        StatusText = $"已保存模板「{NewName}」";
    }

    [ObservableProperty]
    private string _statusText = "";

    [RelayCommand]
    private void DeleteSelected()
    {
        if (SelectedTemplate == null || SelectedTemplate.IsBuiltIn)
        {
            MessageBox.Show("内置模板不可删除", "参数模板");
            return;
        }
        _service.Delete(SelectedTemplate.Id);
        Refresh();
    }

    [RelayCommand]
    private void ApplyToWorkspace()
    {
        if (SelectedTemplate == null) return;
        _workspace.ApplyTemplate(SelectedTemplate);
        StatusText = $"已应用模板「{SelectedTemplate.Name}」到当前任务";
    }
}
