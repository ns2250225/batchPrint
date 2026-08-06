using System.IO;
using System.Text;
using System.Text.Json;
using BatchPrint.Core.Enums;
using BatchPrint.Core.Models;
using BatchPrint.Office;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace BatchPrint.Worker;

/// <summary>
/// 转换子进程（PRD 16.4：Office 自动化隔离，避免 Office 崩溃导致主应用退出 / COM 残留）。
/// 用法：
///   BatchPrint.Worker convert --engine office|libreoffice --type word|excel|ppt|docx|... --input "file" --output "dir" [--settings "{json}"] [--soffice "path"] [--timeout 120]
/// 输出（stdout）：JSON 结果 { success, pdfPath, pageCount, engine, error }
/// </summary>
public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        var parsed = ParseArgs(args);
        var result = new WorkerResult { Success = false };

        try
        {
            if (!parsed.TryGetValue("input", out var input) || !File.Exists(input))
            {
                result.Error = $"输入文件不存在：{input}";
                WriteResult(result);
                return 2;
            }
            var outputDir = parsed.GetValueOrDefault("output") ?? Path.GetTempPath();
            Directory.CreateDirectory(outputDir);
            var type = Enum.TryParse<DocumentType>(parsed.GetValueOrDefault("type") ?? "", true, out var docType)
                ? docType : DocumentType.Unknown;
            var engine = parsed.GetValueOrDefault("engine") ?? "auto";
            var timeout = int.TryParse(parsed.GetValueOrDefault("timeout"), out var t) ? t : 120;
            var settings = !string.IsNullOrEmpty(parsed.GetValueOrDefault("settings"))
                ? JsonSerializer.Deserialize<FilePrintSettings>(parsed["settings"]) ?? new FilePrintSettings()
                : new FilePrintSettings();

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(timeout));

            if (engine == "wps")
            {
                if (!CanWps(docType))
                {
                    result.Error = $"该文件类型 {docType} 无法通过 WPS 转换";
                    WriteResult(result);
                    return 3;
                }
                var wps = new WpsConverter(NullLogger<WpsConverter>.Instance);
                var wpsPdf = await Task.Run(() => wps.ConvertToPdf(input, docType, settings, outputDir), cts.Token);
                result.Success = true;
                result.PdfPath = wpsPdf;
                result.Engine = "wps";
            }
            else if (engine == "libreoffice")
            {
                var soffice = parsed.GetValueOrDefault("soffice") ?? BatchPrint.LibreOffice.LibreOfficeDetector.FindExecutable();
                if (string.IsNullOrEmpty(soffice) || !File.Exists(soffice))
                {
                    result.Error = "未找到 LibreOffice，请安装或指定 soffice.exe 路径";
                    WriteResult(result);
                    return 3;
                }
                var conv = new BatchPrint.LibreOffice.LibreOfficeConverter(NullLogger<BatchPrint.LibreOffice.LibreOfficeConverter>.Instance);
                var pdf = await conv.ConvertToPdfAsync(soffice, input, outputDir, timeout, cts.Token);
                result.Success = true;
                result.PdfPath = pdf;
                result.Engine = "libreoffice";
            }
            else
            {
                if (!CanOffice(docType))
                {
                    result.Error = $"该文件类型 {docType} 无法通过 Office 转换";
                    WriteResult(result);
                    return 3;
                }
                var converter = new OfficeConverter(NullLogger<OfficeConverter>.Instance);
                var pdf = await Task.Run(() => converter.ConvertToPdf(input, docType, settings, outputDir), cts.Token);
                result.Success = true;
                result.PdfPath = pdf;
                result.Engine = "office";
            }
        }
        catch (OperationCanceledException)
        {
            result.Error = "转换超时";
        }
        catch (Exception ex)
        {
            result.Error = ex.Message;
        }

        WriteResult(result);
        return result.Success ? 0 : 1;
    }

    private static bool CanOffice(DocumentType type) => type switch
    {
        DocumentType.Word => OfficeDetector.IsWordInstalled(),
        DocumentType.Excel => OfficeDetector.IsExcelInstalled(),
        DocumentType.PowerPoint => OfficeDetector.IsPowerPointInstalled(),
        _ => false,
    };

    private static bool CanWps(DocumentType type) => WpsDetector.GetWpsType(type) != null;

    private static Dictionary<string, string> ParseArgs(string[] args)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (args[i].StartsWith("--"))
                result[args[i][2..]] = args[i + 1];
        }
        return result;
    }

    private static void WriteResult(WorkerResult r)
    {
        try
        {
            // WinExe 无控制台窗口：直接向 stdout 写 UTF-8 字节（App 端以 UTF-8 解码读取 JSON）
            var json = JsonSerializer.Serialize(r);
            using var stdout = Console.OpenStandardOutput();
            var bytes = Encoding.UTF8.GetBytes(json);
            stdout.Write(bytes, 0, bytes.Length);
            stdout.Flush();
        }
        catch
        {
            // stdout 无效（如直接双击运行）时忽略
        }
    }
}

public sealed class WorkerResult
{
    public bool Success { get; set; }
    public string? PdfPath { get; set; }
    public int PageCount { get; set; }
    public string? Engine { get; set; }
    public string? Error { get; set; }
}
