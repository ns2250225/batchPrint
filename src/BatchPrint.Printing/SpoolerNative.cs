using System.ComponentModel;
using System.Runtime.InteropServices;

namespace BatchPrint.Printing;

/// <summary>Win32 打印 Spooler API（winspool.drv）——暂停/恢复/取消必须用 SetJob 实现，
/// System.Printing 的 PrintSystemJobInfo.Pause/Resume/Cancel 在 .NET 上会抛 NotSupportedException。</summary>
internal static class SpoolerNative
{
    private const int JOB_CONTROL_PAUSE = 1;
    private const int JOB_CONTROL_RESUME = 2;
    private const int JOB_CONTROL_CANCEL = 3;
    private const int JOB_CONTROL_RESTART = 4;
    private const int JOB_CONTROL_DELETE = 5;

    public static void Pause(string printerName, int jobId) => SetJobControl(printerName, jobId, JOB_CONTROL_PAUSE);
    public static void Resume(string printerName, int jobId) => SetJobControl(printerName, jobId, JOB_CONTROL_RESUME);
    public static void Cancel(string printerName, int jobId) => SetJobControl(printerName, jobId, JOB_CONTROL_CANCEL);
    public static void Restart(string printerName, int jobId) => SetJobControl(printerName, jobId, JOB_CONTROL_RESTART);
    public static void Delete(string printerName, int jobId) => SetJobControl(printerName, jobId, JOB_CONTROL_DELETE);

    private static void SetJobControl(string printerName, int jobId, int command)
    {
        if (!OpenPrinter(printerName, out var hPrinter, IntPtr.Zero))
            throw new Win32Exception(Marshal.GetLastWin32Error(), $"无法打开打印机：{printerName}");

        try
        {
            if (!SetJob(hPrinter, (uint)jobId, 0, IntPtr.Zero, command))
            {
                var err = Marshal.GetLastWin32Error();
                throw err switch
                {
                    // ERROR_INVALID_PRINTER_NAME / ERROR_NO_SUCH_JOB 等给出可读提示
                    1801 => new InvalidOperationException($"找不到打印机：{printerName}"),
                    122 => new InvalidOperationException($"找不到任务 #{jobId}，可能已完成或已被删除"),
                    5 => new InvalidOperationException("权限不足：需要打印管理权限（以管理员身份运行）"),
                    _ => new Win32Exception(err, $"对任务 #{jobId} 执行操作失败"),
                };
            }
        }
        finally
        {
            ClosePrinter(hPrinter);
        }
    }

    [DllImport("winspool.drv", EntryPoint = "OpenPrinterW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenPrinter(string pPrinterName, out IntPtr phPrinter, IntPtr pDefault);

    [DllImport("winspool.drv", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetJob(IntPtr hPrinter, uint jobId, int level, IntPtr pJob, int command);

    [DllImport("winspool.drv", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ClosePrinter(IntPtr hPrinter);
}
