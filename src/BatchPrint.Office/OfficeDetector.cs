using Microsoft.Win32;

namespace BatchPrint.Office;

/// <summary>Microsoft Office 环境检测（PRD 16.2）</summary>
public static class OfficeDetector
{
    public static bool IsWordInstalled() => ProgIdExists("Word.Application");
    public static bool IsExcelInstalled() => ProgIdExists("Excel.Application");
    public static bool IsPowerPointInstalled() => ProgIdExists("PowerPoint.Application");

    private static bool ProgIdExists(string progId)
    {
        try { return Type.GetTypeFromProgID(progId) != null; }
        catch { return false; }
    }

    public static string? GetVersion()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Office\ClickToRun\Configuration");
            var v = key?.GetValue("Version")?.ToString();
            if (!string.IsNullOrEmpty(v)) return v;
        }
        catch { }
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Office\16.0\Common\InstallRoot");
            if (key?.GetValue("Path") != null) return "16.0";
        }
        catch { }
        return null;
    }

    public static int GetBitness()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Office\16.0\Common\InstallRoot");
            return key?.GetValue("Path") != null ? 64 : 32;
        }
        catch { return 0; }
    }
}
