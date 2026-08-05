using System.Diagnostics;
using Microsoft.Win32;

namespace BatchPrint.LibreOffice;

/// <summary>LibreOffice 检测（PRD 16.2 / 34.2）</summary>
public static class LibreOfficeDetector
{
    public static string? FindExecutable()
    {
        // 注册表
        try
        {
            foreach (var hive in new[] { Registry.LocalMachine, Registry.CurrentUser })
            {
                foreach (var sub in new[] { @"SOFTWARE\LibreOffice\UNO\InstallPath", @"SOFTWARE\WOW6432Node\LibreOffice\UNO\InstallPath" })
                {
                    using var key = hive.OpenSubKey(sub);
                    var path = key?.GetValue(null)?.ToString();
                    if (!string.IsNullOrEmpty(path))
                    {
                        var exe = Path.Combine(path, "program", "soffice.exe");
                        if (File.Exists(exe)) return exe;
                    }
                }
            }
        }
        catch { }

        // 常见安装路径
        foreach (var dir in new[]
                 {
                     @"C:\Program Files\LibreOffice\program\soffice.exe",
                     @"C:\Program Files (x86)\LibreOffice\program\soffice.exe",
                     @"C:\Program Files\LibreOffice 7\program\soffice.exe",
                 })
        {
            if (File.Exists(dir)) return dir;
        }

        // PATH
        try
        {
            var env = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
            foreach (var dir in env.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                try
                {
                    var exe = Path.Combine(dir.Trim('"'), "soffice.exe");
                    if (File.Exists(exe)) return exe;
                }
                catch { }
            }
        }
        catch { }
        return null;
    }

    public static string? GetVersion(string? exePath)
    {
        if (exePath == null || !File.Exists(exePath)) return null;
        try
        {
            var psi = new ProcessStartInfo(exePath, "--version")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            using var p = Process.Start(psi);
            if (p == null) return null;
            var outText = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
            p.WaitForExit(10000);
            var first = outText.Split('\n').FirstOrDefault()?.Trim();
            return first;
        }
        catch { return null; }
    }
}
