using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using SkiaSharp;

namespace BatchPrint.Imaging;

/// <summary>图片解码（PRD 7.5：GIF 第一帧、多页 TIFF、HEIC 通过 WIC 扩展、webp/bmp/png/jpg）</summary>
public static class ImageDecoder
{
    public static IReadOnlyList<SKBitmap> DecodePages(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();

        // 多页 TIFF：按多页文档处理（PRD 7.5）
        if (ext is ".tif" or ".tiff")
            return DecodeTiffPages(path);

        // GIF：默认打印第一帧
        if (ext == ".gif")
            return new[] { DecodeSingle(path) }.Where(b => b != null).Cast<SKBitmap>().ToList();

        // HEIC：依赖 Windows 图像扩展（WIC）
        if (ext == ".heic")
            return DecodeWithWic(path);

        var bmp = DecodeSingle(path);
        return bmp == null ? new List<SKBitmap>() : new List<SKBitmap> { bmp };
    }

    private static SKBitmap? DecodeSingle(string path)
    {
        // 优先 SkiaSharp（webp/jpg/png/bmp 等）
        try
        {
            using var stream = File.OpenRead(path);
            var bmp = SKBitmap.Decode(stream);
            if (bmp != null) return bmp.Copy();
        }
        catch { /* 尝试 System.Drawing */ }

        try
        {
            using var b = new Bitmap(path);
            return FromGdiBitmap(b);
        }
        catch { return null; }
    }

    private static IReadOnlyList<SKBitmap> DecodeTiffPages(string path)
    {
        var result = new List<SKBitmap>();
        try
        {
            using var bmp = new Bitmap(path);
            var dim = new FrameDimension(bmp.FrameDimensionsList[0]);
            var count = bmp.GetFrameCount(dim);
            for (var i = 0; i < count; i++)
            {
                bmp.SelectActiveFrame(dim, i);
                var page = FromGdiBitmap(bmp);
                if (page != null) result.Add(page);
            }
        }
        catch
        {
            // GDI+ 无法读取时回退 SkiaSharp 第一帧
            try
            {
                var b = SKBitmap.Decode(path);
                if (b != null) result.Add(b.Copy());
            }
            catch { }
        }
        return result;
    }

    private static IReadOnlyList<SKBitmap> DecodeWithWic(string path)
    {
        // WPF 的 WIC BitmapDecoder 支持 HEIC（需安装"HEIF 图像扩展"）
        try
        {
            using var stream = File.OpenRead(path);
            var decoder = System.Windows.Media.Imaging.BitmapDecoder.Create(stream,
                System.Windows.Media.Imaging.BitmapCreateOptions.PreservePixelFormat,
                System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
            if (decoder == null) return new List<SKBitmap>();
            var result = new List<SKBitmap>();
            foreach (var frame in decoder.Frames)
            {
                var wpfBmp = new System.Windows.Media.Imaging.FormatConvertedBitmap(frame,
                    System.Windows.Media.PixelFormats.Bgra32, null, 0);
                wpfBmp.Freeze();
                var w = wpfBmp.PixelWidth;
                var h = wpfBmp.PixelHeight;
                var stride = w * 4;
                var buffer = new byte[stride * h];
                wpfBmp.CopyPixels(buffer, stride, 0);
                var info = new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
                var sk = new SKBitmap(info);
                System.Runtime.InteropServices.Marshal.Copy(buffer, 0, sk.GetPixels(), buffer.Length);
                result.Add(sk);
            }
            return result;
        }
        catch
        {
            return new List<SKBitmap>();
        }
    }

    private static SKBitmap? FromGdiBitmap(Bitmap b)
    {
        try
        {
            var rect = new Rectangle(0, 0, b.Width, b.Height);
            using var clone = new Bitmap(b.Width, b.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(clone))
            {
                g.Clear(Color.White);
                g.DrawImage(b, rect);
            }
            var data = clone.LockBits(rect, ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            try
            {
                var buffer = new byte[data.Stride * data.Height];
                System.Runtime.InteropServices.Marshal.Copy(data.Scan0, buffer, 0, buffer.Length);
                var info = new SKImageInfo(b.Width, b.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
                var sk = new SKBitmap(info);
                System.Runtime.InteropServices.Marshal.Copy(buffer, 0, sk.GetPixels(), buffer.Length);
                return sk;
            }
            finally
            {
                clone.UnlockBits(data);
            }
        }
        catch { return null; }
    }
}
