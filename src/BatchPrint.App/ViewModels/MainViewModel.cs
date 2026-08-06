using System.Collections.ObjectModel;
using System.Windows;
using BatchPrint.App.Services;
using BatchPrint.Core.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BatchPrint.App.ViewModels;

/// <summary>主窗口导航（PRD 9）</summary>
public sealed partial class MainViewModel : ObservableObject
{
    private readonly IEnvironmentService _environment;
    private readonly HomeViewModel _home;
    private readonly WorkspaceViewModel _workspace;
    private readonly QueueViewModel _queue;
    private readonly PrintersViewModel _printers;
    private readonly TemplatesViewModel _templates;
    private readonly HistoryViewModel _history;
    private readonly SettingsViewModel _settings;

    public ObservableCollection<NavItem> NavItems { get; } = new();

    [ObservableProperty]
    private NavItem? _selectedNavItem;

    [ObservableProperty]
    private object? _currentView;

    [ObservableProperty]
    private string _environmentLine = "正在检测环境…";

    public MainViewModel(
        IEnvironmentService environment,
        HomeViewModel home,
        WorkspaceViewModel workspace,
        QueueViewModel queue,
        PrintersViewModel printers,
        TemplatesViewModel templates,
        HistoryViewModel history,
        SettingsViewModel settings)
    {
        _environment = environment;
        _home = home;
        _workspace = workspace;
        _queue = queue;
        _printers = printers;
        _templates = templates;
        _history = history;
        _settings = settings;

        NavItems.Add(new NavItem("首页", "\u2302", home));
        NavItems.Add(new NavItem("打印工作台", "\uD83D\uDDA8", workspace));
        NavItems.Add(new NavItem("打印队列", "\uD83D\uDD04", queue));
        NavItems.Add(new NavItem("打印机管理", "\uD83D\uDD0C", printers));
        NavItems.Add(new NavItem("参数模板", "\u270E", templates));
        NavItems.Add(new NavItem("历史记录", "\uD83D\uDCC5", history));
        NavItems.Add(new NavItem("设置", "\u2699", settings));

        // 解耦导航：子页面通过事件请求切换工作台
        home.OpenWorkspaceRequested += OpenWorkspace;
        history.OpenWorkspaceRequested += OpenWorkspace;

        SelectedNavItem = NavItems[0];
    }

    partial void OnSelectedNavItemChanged(NavItem? value)
    {
        if (value == null) return;
        CurrentView = value.ViewModel;
    }

    public async Task InitializeAsync()
    {
        var status = await Task.Run(() => _environment.Detect());
        EnvironmentLine = status.PrintSpoolerRunning
            ? $"打印服务：正常 | 已连接打印机：{status.ConnectedPrinters} 台 | Word：{(status.WordInstalled ? "✓" : "✗")} | Excel：{(status.ExcelInstalled ? "✓" : "✗")} | PPT：{(status.PowerPointInstalled ? "✓" : "✗")} | WPS：{(status.WpsInstalled ? "✓" : "✗")} | LibreOffice：{(status.LibreOfficeInstalled ? "✓" : "✗")}"
            : "打印服务：未运行！";

        await _home.RefreshAsync();
        await _printers.RefreshAsync();
        await _queue.StartAsync();
    }

    public void OpenWorkspace() => SelectedNavItem = NavItems[1];
}

public sealed class NavItem
{
    public string Title { get; }
    public string Icon { get; }
    public object ViewModel { get; }
    public NavItem(string title, string icon, object vm)
    {
        Title = title;
        Icon = icon;
        ViewModel = vm;
    }
    public override string ToString() => Title;
}
