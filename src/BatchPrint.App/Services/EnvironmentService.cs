using System.Diagnostics;
using System.ServiceProcess;
using BatchPrint.Core.Models;
using BatchPrint.Core.Services;
using BatchPrint.LibreOffice;
using BatchPrint.Office;

namespace BatchPrint.App.Services;

/// <summary>环境检测服务（PRD 10.2 / 16.2 / 32.3）</summary>
public sealed class EnvironmentService : IEnvironmentService
{
    private readonly IPrinterDiscoveryService _discovery;

    public EnvironmentService(IPrinterDiscoveryService discovery) => _discovery = discovery;

    public EnvironmentStatus Detect()
    {
        var soffice = LibreOfficeDetector.FindExecutable();
        return new EnvironmentStatus
        {
            WordInstalled = OfficeDetector.IsWordInstalled(),
            ExcelInstalled = OfficeDetector.IsExcelInstalled(),
            PowerPointInstalled = OfficeDetector.IsPowerPointInstalled(),
            OfficeVersion = OfficeDetector.GetVersion(),
            OfficeBitness = OfficeDetector.GetBitness(),
            WpsInstalled = WpsDetector.IsWpsInstalled(),
            LibreOfficeInstalled = soffice != null,
            LibreOfficePath = soffice,
            LibreOfficeVersion = LibreOfficeDetector.GetVersion(soffice),
            PdfiumReady = true,
            PrintSpoolerRunning = _discovery.IsSpoolerRunning(),
            ConnectedPrinters = _discovery.GetPrinters().Count,
        };
    }

    public bool TryStartSpooler()
    {
        try
        {
            // 启动 Print Spooler 服务（可能需要管理员权限，PRD 32.3）
            using var sc = new ServiceController("Spooler");
            if (sc.Status == ServiceControllerStatus.Running) return true;
            if (sc.Status is ServiceControllerStatus.Stopped or ServiceControllerStatus.StopPending)
            {
                sc.Start();
                sc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(15));
                return sc.Status == ServiceControllerStatus.Running;
            }
            return false;
        }
        catch
        {
            // 无权限时回退 sc.exe
            try
            {
                var psi = new ProcessStartInfo("sc.exe", "start spooler")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                };
                using var p = Process.Start(psi);
                p?.WaitForExit(15000);
                return p != null && p.ExitCode == 0;
            }
            catch { return false; }
        }
    }
}
