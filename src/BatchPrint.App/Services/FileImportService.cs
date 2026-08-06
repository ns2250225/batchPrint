using System.IO;
using BatchPrint.Core.Enums;
using BatchPrint.Core.Models;
using BatchPrint.Core.Services;
using BatchPrint.Core.Templates;
using BatchPrint.Core.Utils;
using Microsoft.Extensions.Logging;

namespace BatchPrint.App.Services;

/// <summary>文件导入服务实现（PRD 28.1 / 12）</summary>
public sealed class FileImportService : IFileImportService
{
    private readonly ILogger<FileImportService> _logger;
    private readonly IDocumentConversionService _conversion;
    private readonly ITemplateService _templates;
    private readonly ICacheService _cache;
    private readonly ISettingsService _settings;
    private readonly IPrinterDiscoveryService _discovery;

    public FileImportService(
        ILogger<FileImportService> logger,
        IDocumentConversionService conversion,
        ITemplateService templates,
        ICacheService cache,
        ISettingsService settings,
        IPrinterDiscoveryService discovery)
    {
        _logger = logger;
        _conversion = conversion;
        _templates = templates;
        _cache = cache;
        _settings = settings;
        _discovery = discovery;
    }

    public async Task<IReadOnlyList<PrintFileItem>> ImportFilesAsync(IEnumerable<string> paths, bool includeSubFolders = false)
    {
        var settings = _settings.Get();
        var defaultPrinter = settings.UseWindowsDefaultPrinter
            ? _discovery.GetDefaultPrinter()?.Name ?? string.Empty
            : settings.DefaultPrinterName;
        var items = new List<PrintFileItem>();
        var files = new List<string>();
        foreach (var p in paths)
        {
            if (Directory.Exists(p))
                files.AddRange(await EnumerateFolderAsync(p, includeSubFolders));
            else if (File.Exists(p))
                files.Add(p);
        }

        foreach (var path in files)
        {
            var validation = FileFormatDetector.Validate(path, settings);
            var item = new PrintFileItem
            {
                FilePath = path,
                DisplayName = Path.GetFileName(path),
                FileSize = new FileInfo(path).Length,
                FileModifiedTime = File.GetLastWriteTimeUtc(path),
            };
            if (validation.Count > 0)
            {
                item.ProcessStatus = FileProcessStatus.ConvertFailed;
                item.ErrorMessage = string.Join("；", validation);
                item.Warnings.Add(new PrintWarning { Code = "VALIDATE", Message = item.ErrorMessage, Level = WarningLevel.Error });
            }
            else
            {
                item.DocumentType = FileFormatDetector.Detect(path);
                item.ProcessStatus = FileProcessStatus.WaitingParse;

                // 智能应用模板（PRD 23.3）
                var matched = _templates.MatchTemplate(item);
                if (matched != null) item.Settings = matched.Settings.Clone();

                // 未指定打印机时填充默认打印机（PRD 14.3：纸张等能力选项跟随打印机）
                if (string.IsNullOrEmpty(item.Settings.PrinterName) && !string.IsNullOrEmpty(defaultPrinter))
                    item.Settings.PrinterName = defaultPrinter;
            }
            items.Add(item);
        }

        // 自然数字排序（PRD 13.1）
        items = items.OrderBy(x => x.DisplayName, Comparer<string>.Create(HashUtil.NaturalCompare)).ToList();
        for (var i = 0; i < items.Count; i++) items[i].Order = i;

        if (items.Count > 0)
        {
            foreach (var item in items.Take(8)) // 限制并发解析数量
            {
                _ = ParseAsyncSafe(item);
            }
        }
        return items;
    }

    private async Task ParseAsyncSafe(PrintFileItem item)
    {
        try
        {
            var r = await _conversion.ParseAsync(item);
            item.OriginalPageCount = r.PageCount;
            if (r.Success)
            {
                if (item.DocumentType == DocumentType.Pdf)
                {
                    // PDF 无需转换：直接可打印，且可立即预览
                    item.ConvertedPdfPath = item.FilePath;
                    item.ProcessStatus = FileProcessStatus.Ready;
                }
                else
                {
                    item.ProcessStatus = FileProcessStatus.WaitingConvert;
                }
            }
            else
            {
                item.ProcessStatus = FileProcessStatus.ConvertFailed;
                item.ErrorMessage = r.Error;
                item.Warnings.Add(new PrintWarning { Code = "PARSE", Message = r.Error ?? "解析失败", Level = WarningLevel.Error });
            }
        }
        catch (Exception ex)
        {
            item.ProcessStatus = FileProcessStatus.ConvertFailed;
            item.ErrorMessage = ex.Message;
            item.Warnings.Add(new PrintWarning { Code = "PARSE", Message = ex.Message, Level = WarningLevel.Error });
        }
    }

    public async Task<IReadOnlyList<PrintFileItem>> ImportFolderAsync(string folder, bool includeSubFolders = true, bool sortByName = true)
        => await ImportFilesAsync(new[] { folder }, includeSubFolders);

    private async Task<IEnumerable<string>> EnumerateFolderAsync(string folder, bool recursive)
    {
        try
        {
            var all = Directory.EnumerateFiles(folder, "*", recursive
                    ? SearchOption.AllDirectories
                    : SearchOption.TopDirectoryOnly)
                .Where(f => FileFormatDetector.IsSupportedExtension(f))
                .Where(f =>
                {
                    var name = Path.GetFileName(f);
                    return !name.StartsWith('~') && !name.StartsWith('.') && !name.EndsWith(".tmp") && !name.EndsWith(".bak");
                });
            return await Task.FromResult(all.OrderBy(x => x, Comparer<string>.Create(HashUtil.NaturalCompare)));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "扫描文件夹失败 {Folder}", folder);
            return Array.Empty<string>();
        }
    }

    public FileCheckResult CheckFile(PrintFileItem item)
    {
        var result = new FileCheckResult { Exists = File.Exists(item.FilePath) };
        if (!result.Exists) return result;
        try
        {
            var fi = new FileInfo(item.FilePath);
            result.Size = fi.Length;
            result.ModifiedTime = fi.LastWriteTimeUtc;
            if (fi.Length != item.FileSize || fi.LastWriteTimeUtc != item.FileModifiedTime)
            {
                result.Hash = HashUtil.ComputeQuickSha256(item.FilePath);
                result.Changed = !string.IsNullOrEmpty(item.FileHash) && result.Hash != item.FileHash;
            }
        }
        catch { }
        return result;
    }
}
