using BatchPrint.Core.Services;

namespace BatchPrint.Persistence;

/// <summary>缓存与临时文件管理（PRD 25.2 / 25.3 / 26.3）</summary>
public sealed class CacheService : ICacheService
{
    private readonly string _root;

    public CacheService()
    {
        // 默认目录：%LOCALAPPDATA%\BatchPrint\（PRD 25.2）
        _root = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "BatchPrint");
        foreach (var dir in new[] { DatabaseDirectory, CacheDirectory, TempDirectory, ThumbnailDirectory, ConvertedDirectory, LogDirectory, CrashReportDirectory })
            Directory.CreateDirectory(dir);
    }

    public string DatabaseDirectory => Path.Combine(_root, "Database");
    public string CacheDirectory => Path.Combine(_root, "Cache");
    public string TempDirectory => Path.Combine(_root, "Temp");
    public string ThumbnailDirectory => Path.Combine(_root, "Thumbnails");
    public string ConvertedDirectory => Path.Combine(_root, "Converted");
    public string LogDirectory => Path.Combine(_root, "Logs");
    public string CrashReportDirectory => Path.Combine(_root, "CrashReports");

    public string CreateTempFile(string extension, string? prefix = null)
    {
        var name = $"{prefix ?? "tmp"}_{Guid.NewGuid():N}{extension}";
        return Path.Combine(TempDirectory, name);
    }

    /// <summary>清理临时文件（任务结束/崩溃后启动，PRD 26.3）</summary>
    public void CleanupTemp()
    {
        TryDeleteDirContents(TempDirectory);
    }

    public void CleanupExpiredCache(int retentionDays)
    {
        CleanOlderThan(CacheDirectory, retentionDays);
        CleanOlderThan(ThumbnailDirectory, retentionDays);
        CleanOlderThan(ConvertedDirectory, retentionDays);
    }

    public void CleanupExpiredLogs(int retentionDays)
    {
        CleanOlderThan(LogDirectory, retentionDays);
    }

    public void ClearAll()
    {
        foreach (var dir in new[] { CacheDirectory, TempDirectory, ThumbnailDirectory, ConvertedDirectory, LogDirectory })
            TryDeleteDirContents(dir);
    }

    private static void CleanOlderThan(string dir, int days)
    {
        try
        {
            if (!Directory.Exists(dir)) return;
            var cutoff = DateTime.Now.AddDays(-days);
            foreach (var f in Directory.GetFiles(dir))
            {
                try
                {
                    if (File.GetLastWriteTime(f) < cutoff) File.Delete(f);
                }
                catch { }
            }
        }
        catch { }
    }

    private static void TryDeleteDirContents(string dir)
    {
        try
        {
            if (!Directory.Exists(dir)) return;
            foreach (var f in Directory.GetFiles(dir))
            {
                try { File.Delete(f); } catch { }
            }
            foreach (var d in Directory.GetDirectories(dir))
            {
                try { Directory.Delete(d, true); } catch { }
            }
        }
        catch { }
    }
}
