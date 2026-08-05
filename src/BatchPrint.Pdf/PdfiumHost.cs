using PDFiumCore;

namespace BatchPrint.Pdf;

/// <summary>PDFium 全局初始化/销毁（进程生命周期内单例）</summary>
public static class PdfiumHost
{
    private static readonly object Sync = new();
    private static int _refCount;
    private static FPDF_LIBRARY_CONFIG_? _config;

    public static void Initialize()
    {
        lock (Sync)
        {
            if (_refCount++ == 0)
            {
                _config = new FPDF_LIBRARY_CONFIG_();
                fpdfview.FPDF_InitLibraryWithConfig(_config);
            }
        }
    }

    public static void Shutdown()
    {
        lock (Sync)
        {
            if (_refCount > 0 && --_refCount == 0)
            {
                fpdfview.FPDF_DestroyLibrary();
                _config?.Dispose();
                _config = null;
            }
        }
    }
}

/// <summary>PDFium 错误码（pdfium.h FPDF_ERR_*）</summary>
public static class PdfiumErrors
{
    public const ulong Success = 0;
    public const ulong Unknown = 1;
    public const ulong File = 2;
    public const ulong Format = 3;
    public const ulong Password = 4;
    public const ulong Security = 5;
    public const ulong Page = 6;
}
