using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using BatchPrint.Core.Models;
using BatchPrint.Core.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BatchPrint.App.ViewModels;

/// <summary>历史记录（PRD 24：批量任务、文件记录、重新打印、隐私清理）</summary>
public sealed partial class HistoryViewModel : ObservableObject
{
    private readonly IHistoryService _history;
    private readonly WorkspaceViewModel _workspace;

    /// <summary>请求切换到工作台（由 MainViewModel 订阅，避免循环依赖）</summary>
    public event Action? OpenWorkspaceRequested;

    public ObservableCollection<HistoryEntry> Entries { get; } = new();

    [ObservableProperty]
    private HistoryEntry? _selectedEntry;

    public HistoryViewModel(IHistoryService history, WorkspaceViewModel workspace)
    {
        _history = history;
        _workspace = workspace;
        Refresh();
    }

    public void Refresh()
    {
        Entries.Clear();
        foreach (var e in _history.GetHistory(100)) Entries.Add(e);
    }

    [RelayCommand]
    private void OpenSelected()
    {
        if (SelectedEntry == null) return;
        var project = _history.LoadProject(SelectedEntry.ProjectId);
        if (project == null)
        {
            MessageBox.Show("任务数据不存在或已损坏", "历史记录");
            return;
        }
        // 文件变化检测（PRD 24.2）
        var changed = project.Files.Where(f => !File.Exists(f.FilePath)).Select(f => f.DisplayName).ToList();
        if (changed.Count > 0)
        {
            var r = MessageBox.Show($"以下源文件已不存在：\n{string.Join("\n", changed.Take(10))}\n\n仍要打开任务吗？",
                "文件变化检测", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (r != MessageBoxResult.Yes) return;
        }
        _workspace.LoadProject(project);
        OpenWorkspaceRequested?.Invoke();
    }

    [RelayCommand]
    private void DeleteSelected()
    {
        if (SelectedEntry == null) return;
        _history.DeleteHistory(SelectedEntry.ProjectId);
        Refresh();
    }

    [RelayCommand]
    private void ClearAll()
    {
        var r = MessageBox.Show("确定清空全部历史记录？此操作不可恢复。", "历史记录",
            MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (r != MessageBoxResult.Yes) return;
        _history.ClearHistory();
        Refresh();
    }
}
