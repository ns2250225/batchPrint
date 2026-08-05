using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace BatchPrint.LibreOffice;

/// <summary>LibreOffice Headless 转换（PRD 16.1 第二层 / 16.5 隔离）</summary>
public sealed class LibreOfficeConverter
{
    private readonly ILogger<LibreOfficeConverter> _logger;

    public LibreOfficeConverter(ILogger<LibreOfficeConverter> logger) => _logger = logger;

    /// <summary>
    /// 转换文件为 PDF。
    /// </summary>
    /// <param name="sofficePath">soffice.exe 路径</param>
    /// <param name="inputPath">源文件（doc/docx/xls/xlsx/ppt/pptx/odt/ods/odp/csv 等）</param>
    /// <param name="outputDir">输出目录</param>
    /// <param name="timeoutSeconds">超时秒数（PRD 32.6 转换超时）</param>
    public async Task<string> ConvertToPdfAsync(string sofficePath, string inputPath, string outputDir,
        int timeoutSeconds = 120, CancellationToken ct = default)
    {
        Directory.CreateDirectory(outputDir);
        // 独立用户配置目录（PRD 16.5）：避免多个转换任务互相冲突、污染用户配置
        var userProfile = Path.Combine(Path.GetTempPath(), "bp_lo_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(userProfile);

        var args = new List<string>
        {
            $"-env:UserInstallation=file:///{userProfile.Replace('\\', '/')}",
            "--headless",
            "--norestore",
            "--nolockcheck",
            "--nodefault",
            "--nofirststartwizard",
            "--convert-to",
            "pdf",
            "--outdir",
            $"\"{outputDir}\"",
            $"\"{inputPath}\"",
        };

        var psi = new ProcessStartInfo(sofficePath, string.Join(" ", args))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        using var process = Process.Start(psi)
            ?? throw new InvalidOperationException("无法启动 LibreOffice 进程");

        var stdoutTask = process.StandardOutput.ReadToEndAsync(ct);
        var stderrTask = process.StandardError.ReadToEndAsync(ct);

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
        try
        {
            await process.WaitForExitAsync(cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            TryKill(process);
            throw new TimeoutException($"LibreOffice 转换超时（>{timeoutSeconds} 秒）：{Path.GetFileName(inputPath)}");
        }

        var stdout = await stdoutTask.ConfigureAwait(false);
        var stderr = await stderrTask.ConfigureAwait(false);
        _logger.LogDebug("LibreOffice 转换完成 exit={Exit} stdout={Stdout} stderr={Stderr}", process.ExitCode, stdout, stderr);

        var pdfName = Path.GetFileNameWithoutExtension(inputPath) + ".pdf";
        var pdfPath = Path.Combine(outputDir, pdfName);
        if (!File.Exists(pdfPath))
        {
            // 某些情况下输出文件名含扩展名变体
            pdfPath = Directory.GetFiles(outputDir, "*.pdf").FirstOrDefault()
                      ?? throw new InvalidOperationException($"LibreOffice 转换失败：{stderr}");
        }
        return pdfPath;
    }

    private static void TryKill(Process p)
    {
        try
        {
            if (!p.HasExited) p.Kill(entireProcessTree: true);
        }
        catch { /* 已退出 */ }
    }
}
