using System.IO;
using System.Windows;
using System.Windows.Threading;
using BatchPrint.App.Services;
using BatchPrint.App.ViewModels;
using BatchPrint.App.Views;
using BatchPrint.Core.Models;
using BatchPrint.Core.PrintPlanning;
using BatchPrint.Core.Services;
using BatchPrint.Imaging;
using BatchPrint.Pdf;
using BatchPrint.Persistence;
using BatchPrint.Printing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Events;

namespace BatchPrint.App;

public partial class App : Application
{
    public static ServiceProvider Services { get; private set; } = null!;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // 启动崩溃恢复：清理上次遗留的临时文件（PRD 26.3）
        var bootCache = new CacheService();
        bootCache.CleanupTemp();

        // Serilog（PRD 33：日志不包含文档正文）
        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
            .WriteTo.File(
                path: Path.Combine(bootCache.LogDirectory, "app-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 30,
                outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] {SourceContext} {Message:lj}{NewLine}{Exception}")
            .CreateLogger();

        var services = new ServiceCollection();
        ConfigureServices(services);
        Services = services.BuildServiceProvider();

        // 设置全局异常处理（崩溃日志）
        DispatcherUnhandledException += (_, args) =>
        {
            Log.Fatal(args.Exception, "未处理的 UI 异常");
            File.WriteAllText(Path.Combine(bootCache.CrashReportDirectory, $"crash-{DateTime.Now:yyyyMMdd-HHmmss}.log"),
                $"{DateTime.Now:o}\n{args.Exception}");
            args.Handled = true;
            MessageBox.Show($"发生未处理的错误：{args.Exception.Message}\n\n详细信息已写入日志。", "批量打印助手",
                MessageBoxButton.OK, MessageBoxImage.Error);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            Log.Fatal(args.ExceptionObject as Exception, "未处理的异常");
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Log.Error(args.Exception, "未观察的任务异常");
            args.SetObserved();
        };

        var mainWindow = Services.GetRequiredService<MainWindow>();
        mainWindow.Show();
    }

    private static void ConfigureServices(IServiceCollection services)
    {
        services.AddLogging(builder => builder.AddSerilog(dispose: true));

        // 基础设施
        services.AddSingleton<ICacheService, CacheService>();
        services.AddSingleton<ISettingsService, DatabaseService>();
        services.AddSingleton<ITemplateService, DatabaseService>();
        services.AddSingleton<IHistoryService, DatabaseService>();

        // 打印
        services.AddSingleton<IPrinterDiscoveryService, PrinterDiscoveryService>();
        services.AddSingleton<IPrintCapabilityService, PrintCapabilityService>();
        services.AddSingleton<IPrintQueueMonitor, PrintQueueMonitor>();
        services.AddSingleton<IPdfRenderService, PdfRenderService>();
        services.AddSingleton<IPrintPageRenderer, PrintPageRenderer>();
        services.AddSingleton<IPrintSubmissionService, PrintSubmissionService>();
        services.AddSingleton<IPrintPlanningService, TaskPlanner>();

        // 文档
        services.AddSingleton<IDocumentConversionService, DocumentConversionService>();
        services.AddSingleton<IFileImportService, FileImportService>();
        services.AddSingleton<IEnvironmentService, EnvironmentService>();

        // 会话
        services.AddSingleton<PrintSessionService>();

        // UI
        services.AddSingleton<MainWindow>();
        services.AddSingleton<MainViewModel>();
        services.AddSingleton<HomeViewModel>();
        services.AddSingleton<WorkspaceViewModel>();
        services.AddSingleton<QueueViewModel>();
        services.AddSingleton<PrintersViewModel>();
        services.AddSingleton<TemplatesViewModel>();
        services.AddSingleton<HistoryViewModel>();
        services.AddSingleton<SettingsViewModel>();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        var settings = Services.GetService<ISettingsService>()?.Get();
        try
        {
            if (settings?.CleanTempOnExit == true)
            {
                var cache = Services.GetService<ICacheService>();
                cache?.CleanupTemp();
            }
        }
        catch { }
        Log.CloseAndFlush();
        base.OnExit(e);
    }
}
