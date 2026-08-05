using System.IO;
using System.Runtime.InteropServices;
using BatchPrint.Core.Services;
using PDFiumCore;
using SkiaSharp;

namespace BatchPrint.Pdf;

/// <summary>PDFium 渲染服务（PRD 28.3 / 17：解析、渲染、缩略图、页面尺寸、旋转、密码）</summary>
public sealed class PdfRenderService : IPdfRenderService
{
    private readonly object _sync = new();

    public PdfRenderService()
    {
        PdfiumHost.Initialize();
    }

    public IDisposable Open(string path, string? password = null)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("PDF 文件不存在", path);
        // 从内存加载文档，避免 PDFium 对中文/非 ASCII 路径的编码问题
        var data = File.ReadAllBytes(path);
        return OpenBytes(data, password);
    }

    internal IDisposable OpenBytes(byte[] data, string? password = null)
    {
        var buffer = Marshal.AllocHGlobal(data.Length);
        try
        {
            Marshal.Copy(data, 0, buffer, data.Length);
            FpdfDocumentT? doc;
            lock (_sync)
            {
                doc = fpdfview.FPDF_LoadMemDocument(buffer, data.Length, password ?? string.Empty);
                if (doc == null)
                {
                    var err = fpdfview.FPDF_GetLastError();
                    var uerr = (ulong)err;
                    if (uerr == PdfiumErrors.Password)
                        throw new InvalidOperationException("PDF 已加密，需要密码或密码错误");
                    if (uerr == PdfiumErrors.Format)
                        throw new InvalidOperationException("PDF 文件格式无效或已损坏");
                    if (uerr == PdfiumErrors.Security)
                        throw new InvalidOperationException("PDF 受安全策略限制，无法打开");
                    throw new InvalidOperationException($"PDF 打开失败（错误码 {uerr}）");
                }
            }
            // 文档持有内存缓冲区（PDFium 要求缓冲在文档打开期间有效）
            return new PdfDocumentHandle(this, doc, buffer);
        }
        catch
        {
            Marshal.FreeHGlobal(buffer);
            throw;
        }
    }

    public int GetPageCount(IDisposable doc)
    {
        var handle = Require(doc);
        lock (_sync) return fpdfview.FPDF_GetPageCount(handle.Document);
    }

    public (double Width, double Height) GetPageSize(IDisposable doc, int pageIndex)
    {
        var handle = Require(doc);
        lock (_sync)
        {
            using var page = LoadPage(handle, pageIndex);
            var w = fpdfview.FPDF_GetPageWidth(page.Page);
            var h = fpdfview.FPDF_GetPageHeight(page.Page);
            var rot = fpdf_edit.FPDFPageGetRotation(page.Page) % 2;
            return rot == 1 ? (h, w) : (w, h);
        }
    }

    public byte[] RenderPage(IDisposable doc, int pageIndex, double scale, PdfRenderFormat format = PdfRenderFormat.Png)
    {
        using var ms = new MemoryStream();
        RenderPageToStream(doc, pageIndex, scale, ms, format);
        return ms.ToArray();
    }

    public void RenderPageToStream(IDisposable doc, int pageIndex, double scale, Stream output, PdfRenderFormat format = PdfRenderFormat.Png)
    {
        var handle = Require(doc);
        lock (_sync)
        {
            using var page = LoadPage(handle, pageIndex);
            RenderPageCore(page.Page, scale, output, format, 0);
        }
    }

    internal IDisposable OpenPage(IDisposable doc, int pageIndex)
    {
        var handle = Require(doc);
        lock (_sync)
        {
            return LoadPage(handle, pageIndex);
        }
    }

    /// <summary>加载并渲染页面为独立 SKBitmap（供拼版使用）</summary>
    internal SKBitmap RenderPageToBitmap(IDisposable doc, int pageIndex, double scale, int extraRotation)
    {
        var handle = Require(doc);
        lock (_sync)
        {
            using var page = LoadPage(handle, pageIndex);
            return RenderPageToBitmapCore(page.Page, scale, extraRotation);
        }
    }

    /// <summary>渲染页面为独立 SKBitmap（供拼版使用）</summary>
    internal SKBitmap RenderPageToBitmapCore(FpdfPageT page, double scale, int extraRotation)
    {
        var wPt = fpdfview.FPDF_GetPageWidth(page);
        var hPt = fpdfview.FPDF_GetPageHeight(page);
        var rot = (fpdf_edit.FPDFPageGetRotation(page) + extraRotation) % 4;
        var swapped = rot % 2 == 1;
        var widthPx = (int)Math.Max(1, Math.Ceiling((swapped ? hPt : wPt) * scale));
        var heightPx = (int)Math.Max(1, Math.Ceiling((swapped ? wPt : hPt) * scale));

        var bitmap = fpdfview.FPDFBitmapCreate(widthPx, heightPx, 1);
        try
        {
            fpdfview.FPDFBitmapFillRect(bitmap, 0, 0, widthPx, heightPx, 0xFFFFFFFF);
            fpdfview.FPDF_RenderPageBitmap(bitmap, page, 0, 0, widthPx, heightPx, rot, 0x41);
            var buffer = fpdfview.FPDFBitmapGetBuffer(bitmap);
            var stride = fpdfview.FPDFBitmapGetStride(bitmap);
            if (buffer == IntPtr.Zero) throw new InvalidOperationException("PDF 渲染失败：位图缓冲区为空");

            var info = new SKImageInfo(widthPx, heightPx, SKColorType.Bgra8888, SKAlphaType.Unpremul);
            using var tmp = new SKBitmap();
            tmp.InstallPixels(info, buffer, stride);
            // 复制为独立位图（PDFium buffer 在 Destroy 后失效）
            return tmp.Copy();
        }
        finally
        {
            fpdfview.FPDFBitmapDestroy(bitmap);
        }
    }

    /// <summary>渲染页面，可指定额外旋转（0-3，90 度）与最大尺寸</summary>
    internal void RenderPageCore(FpdfPageT page, double scale, Stream output, PdfRenderFormat format, int extraRotation)
    {
        var wPt = fpdfview.FPDF_GetPageWidth(page);
        var hPt = fpdfview.FPDF_GetPageHeight(page);
        var rot = (fpdf_edit.FPDFPageGetRotation(page) + extraRotation) % 4;
        var swapped = rot % 2 == 1;
        var widthPx = (int)Math.Max(1, Math.Ceiling((swapped ? hPt : wPt) * scale));
        var heightPx = (int)Math.Max(1, Math.Ceiling((swapped ? wPt : hPt) * scale));

        var bitmap = fpdfview.FPDFBitmapCreate(widthPx, heightPx, 1);
        try
        {
            fpdfview.FPDFBitmapFillRect(bitmap, 0, 0, widthPx, heightPx, 0xFFFFFFFF);
            // flags: FPDF_ANNOT(0x01) | FPDF_PRINTING(0x40)
            fpdfview.FPDF_RenderPageBitmap(bitmap, page, 0, 0, widthPx, heightPx, rot, 0x41);

            var buffer = fpdfview.FPDFBitmapGetBuffer(bitmap);
            var stride = fpdfview.FPDFBitmapGetStride(bitmap);
            if (buffer == IntPtr.Zero) throw new InvalidOperationException("PDF 渲染失败：位图缓冲区为空");

            var info = new SKImageInfo(widthPx, heightPx, SKColorType.Bgra8888, SKAlphaType.Unpremul);
            using var skBitmap = new SKBitmap();
            skBitmap.InstallPixels(info, buffer, stride);

            var encFormat = format switch
            {
                PdfRenderFormat.Jpeg => SKEncodedImageFormat.Jpeg,
                PdfRenderFormat.Bmp => SKEncodedImageFormat.Bmp,
                _ => SKEncodedImageFormat.Png,
            };
            using var image = SKImage.FromBitmap(skBitmap);
            using var data = image.Encode(encFormat, 92);
            data.SaveTo(output);
        }
        finally
        {
            fpdfview.FPDFBitmapDestroy(bitmap);
        }
    }

    private PdfPageHandle LoadPage(PdfDocumentHandle handle, int pageIndex)
    {
        var page = fpdfview.FPDF_LoadPage(handle.Document, pageIndex);
        if (page == null) throw new InvalidOperationException($"PDF 页面 {pageIndex + 1} 加载失败");
        return new PdfPageHandle(page);
    }

    private static PdfDocumentHandle Require(IDisposable doc)
        => doc as PdfDocumentHandle ?? throw new ArgumentException("无效的 PDF 文档句柄", nameof(doc));

    private sealed class PdfDocumentHandle : IDisposable
    {
        private readonly PdfRenderService _owner;
        private readonly IntPtr _buffer;
        public FpdfDocumentT Document { get; }
        public bool Disposed { get; private set; }

        public PdfDocumentHandle(PdfRenderService owner, FpdfDocumentT doc, IntPtr buffer)
        {
            _owner = owner;
            Document = doc;
            _buffer = buffer;
        }

        public void Dispose()
        {
            if (Disposed) return;
            Disposed = true;
            lock (_owner._sync)
            {
                if (Document != null) fpdfview.FPDF_CloseDocument(Document);
            }
            if (_buffer != IntPtr.Zero) Marshal.FreeHGlobal(_buffer);
            GC.SuppressFinalize(this);
        }
    }

    private sealed class PdfPageHandle : IDisposable
    {
        public FpdfPageT Page { get; }
        private bool _disposed;
        public PdfPageHandle(FpdfPageT page) => Page = page;
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (Page != null) fpdfview.FPDF_ClosePage(Page);
            GC.SuppressFinalize(this);
        }
    }
}
