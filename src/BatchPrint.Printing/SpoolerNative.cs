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

    /// <summary>枚举队列任务（JOB_INFO_1）。System.Printing 的 GetPrintJobInfoCollection 在某些打印机上返回空。</summary>
    public static List<NativeJob> EnumJobs(string printerName)
    {
        var result = new List<NativeJob>();
        if (!OpenPrinter(printerName, out var hPrinter, IntPtr.Zero))
            return result;
        try
        {
            uint needed = 0, returned = 0;
            if (!EnumJobs(hPrinter, 0, 0xFFFFFFFF, 1, IntPtr.Zero, 0, out needed, out returned))
            {
                var err = Marshal.GetLastWin32Error();
                if (err != 122) return result; // 仅 ERROR_INSUFFICIENT_BUFFER(122) 是正常流程
            }
            if (needed == 0) return result;

            var buffer = Marshal.AllocHGlobal((int)needed);
            try
            {
                if (!EnumJobs(hPrinter, 0, 0xFFFFFFFF, 1, buffer, needed, out needed, out returned))
                    return result;

                var stride = Marshal.SizeOf<JOB_INFO_1>();
                for (var i = 0; i < returned; i++)
                {
                    var info = Marshal.PtrToStructure<JOB_INFO_1>(buffer + i * stride);
                    result.Add(new NativeJob
                    {
                        JobId = (int)info.JobId,
                        Document = Marshal.PtrToStringUni(info.pDocument) ?? string.Empty,
                        Status = (int)info.Status,
                        TotalPages = (int)info.TotalPages,
                        PagesPrinted = (int)info.PagesPrinted,
                        Submitted = info.Submitted.ToDateTime(),
                    });
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        finally
        {
            ClosePrinter(hPrinter);
        }
        return result;
    }

    // JOB_STATUS 位标志
    public const int StatusPaused = 0x00000001;
    public const int StatusError = 0x00000002;
    public const int StatusDeleting = 0x00000004;
    public const int StatusSpooling = 0x00000008;
    public const int StatusPrinting = 0x00000010;
    public const int StatusOffline = 0x00000020;
    public const int StatusPaperOut = 0x00000040;
    public const int StatusPrinted = 0x00000080;
    public const int StatusDeleted = 0x00000100;
    public const int StatusBlocked = 0x00000200;
    public const int StatusUserIntervention = 0x00000400;
    public const int StatusRestart = 0x00000800;
    public const int StatusComplete = 0x00001000;
    public const int StatusRetained = 0x00002000;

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

    [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetJob(IntPtr hPrinter, uint jobId, int level, IntPtr pJob, int command);

    [DllImport("winspool.drv", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ClosePrinter(IntPtr hPrinter);

    [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumJobs(IntPtr hPrinter, uint firstJob, uint noJobs, uint level,
        IntPtr pJob, uint cbBuf, out uint pcbNeeded, out uint pcReturned);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct JOB_INFO_1
    {
        public uint JobId;
        public IntPtr pPrinterName;
        public IntPtr pMachineName;
        public IntPtr pUserName;
        public IntPtr pDocument;
        public IntPtr pDatatype;
        public IntPtr pStatus;
        public uint Status;
        public uint Priority;
        public uint Position;
        public uint TotalPages;
        public uint PagesPrinted;
        public SYSTEMTIME Submitted;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEMTIME
    {
        public ushort wYear;
        public ushort wMonth;
        public ushort wDayOfWeek;
        public ushort wDay;
        public ushort wHour;
        public ushort wMinute;
        public ushort wSecond;
        public ushort wMilliseconds;

        public DateTime ToDateTime() => new(wYear, wMonth, wDay, wHour, wMinute, wSecond, wMilliseconds);
    }
}

/// <summary>Win32 枚举到的队列任务</summary>
public sealed class NativeJob
{
    public int JobId { get; init; }
    public string Document { get; init; } = string.Empty;
    public int Status { get; init; }
    public int TotalPages { get; init; }
    public int PagesPrinted { get; init; }
    public DateTime Submitted { get; init; }
}
