using System.IO;
using BatchPrint.Core.Enums;
using BatchPrint.Core.Models;
using SkiaSharp;

namespace BatchPrint.Imaging;

/// <summary>图片拼版（PRD 7.5：证件照排版、联系表、多图拼版、旋转、边框、文件名/拍摄时间、颜色调整）</summary>
public static class ImageImposer
{
    /// <summary>
    /// 把图片页面排版到纸张位图。
    /// </summary>
    /// <param name="settings">图片专属参数</param>
    /// <param name="pages">源图片（一张图 = 一页）</param>
    /// <param name="paperWmm">纸张宽（毫米）</param>
    /// <param name="paperHmm">纸张高（毫米）</param>
    /// <param name="dpi">渲染 DPI</param>
    /// <param name="filePaths">与 pages 对应的文件路径（用于打印文件名/拍摄时间）</param>
    public static IReadOnlyList<SKBitmap> Impose(
        ImagePrintSettings settings,
        IReadOnlyList<SKBitmap> pages,
        double paperWmm,
        double paperHmm,
        double dpi,
        IReadOnlyList<string>? filePaths = null)
    {
        return settings.ImpositionMode switch
        {
            ImageImpositionMode.IdPhoto => ImposeIdPhoto(settings, pages, paperWmm, paperHmm, dpi),
            ImageImpositionMode.ContactSheet => ImposeContactSheet(settings, pages, paperWmm, paperHmm, dpi, filePaths),
            ImageImpositionMode.Multiple => ImposeGrid(settings, pages, paperWmm, paperHmm, dpi, filePaths),
            _ => ImposeOnePerPage(settings, pages, paperWmm, paperHmm, dpi, filePaths),
        };
    }

    /// <summary>一张图片一页（PRD 7.5）</summary>
    private static IReadOnlyList<SKBitmap> ImposeOnePerPage(
        ImagePrintSettings s, IReadOnlyList<SKBitmap> pages, double paperWmm, double paperHmm, double dpi,
        IReadOnlyList<string>? filePaths)
    {
        var result = new List<SKBitmap>();
        var (w, h) = ToPx(paperWmm, paperHmm, dpi);
        for (var i = 0; i < pages.Count; i++)
        {
            using var canvasBitmap = NewPage(w, h);
            using var canvas = new SKCanvas(canvasBitmap);
            canvas.Clear(SKColors.White);
            var margin = (int)(8 / 25.4 * dpi);
            var rect = SKRect.Create(margin, margin, w - margin * 2, h - margin * 2);
            DrawSingle(canvas, pages[i], rect, s);
            DrawCaption(canvas, s, filePaths?[i], rect, dpi);
            result.Add(canvasBitmap.Copy());
        }
        return result;
    }

    /// <summary>证件照排版（PRD 7.5）</summary>
    private static IReadOnlyList<SKBitmap> ImposeIdPhoto(
        ImagePrintSettings s, IReadOnlyList<SKBitmap> pages, double paperWmm, double paperHmm, double dpi)
    {
        var result = new List<SKBitmap>();
        foreach (var photo in pages)
        {
            var (w, h) = ToPx(paperWmm, paperHmm, dpi);
            using var canvasBitmap = NewPage(w, h);
            using var canvas = new SKCanvas(canvasBitmap);
            canvas.Clear(SKColors.White);

            var photoW = s.IdPhotoWidthMm / 25.4 * dpi;
            var photoH = s.IdPhotoHeightMm / 25.4 * dpi;
            var gap = 4 / 25.4 * dpi;
            var margin = 10 / 25.4 * dpi;
            var cols = Math.Max(1, (int)Math.Floor((w - margin * 2 + gap) / (photoW + gap)));
            var rows = Math.Max(1, (int)Math.Floor((h - margin * 2 + gap) / (photoH + gap)));
            var startX = (w - (cols * photoW + (cols - 1) * gap)) / 2;
            var startY = (h - (rows * photoH + (rows - 1) * gap)) / 2;

            for (var r = 0; r < rows; r++)
            {
                for (var c = 0; c < cols; c++)
                {
                    var x = startX + c * (photoW + gap);
                    var y = startY + r * (photoH + gap);
                    var rect = SKRect.Create((float)x, (float)y, (float)photoW, (float)photoH);
                    DrawFit(photo, canvas, rect, ImageFitMode.FillCrop);
                    // 裁剪线
                    canvas.DrawRect(rect, new SKPaint { Color = SKColors.Gray, Style = SKPaintStyle.Stroke, StrokeWidth = 1 });
                }
            }
            result.Add(canvasBitmap.Copy());
        }
        return result;
    }

    /// <summary>联系表（PRD 7.5）</summary>
    private static IReadOnlyList<SKBitmap> ImposeContactSheet(
        ImagePrintSettings s, IReadOnlyList<SKBitmap> pages, double paperWmm, double paperHmm, double dpi,
        IReadOnlyList<string>? filePaths)
    {
        var result = new List<SKBitmap>();
        var cols = Math.Max(1, s.ContactSheetColumns);
        var rows = Math.Max(1, s.ContactSheetRows);
        var perSheet = cols * rows;
        foreach (var chunk in pages.Chunk(perSheet))
        {
            var (w, h) = ToPx(paperWmm, paperHmm, dpi);
            using var canvasBitmap = NewPage(w, h);
            using var canvas = new SKCanvas(canvasBitmap);
            canvas.Clear(SKColors.White);
            var margin = (int)(8 / 25.4 * dpi);
            var cellW = (w - margin * 2) / cols;
            var cellH = (h - margin * 2) / rows;
            var captionH = 14 / 25.4 * dpi;

            for (var i = 0; i < chunk.Length; i++)
            {
                var (col, row) = (i % cols, i / cols);
                var cell = SKRect.Create((float)(margin + col * cellW), (float)(margin + row * cellH), (float)cellW, (float)cellH);
                var imgRect = SKRect.Create(cell.Left, cell.Top, cell.Width, cell.Height - (float)captionH);
                DrawFit(chunk[i], canvas, imgRect, ImageFitMode.FitProportional);
                if (s.PrintFileName && filePaths != null && i < filePaths.Count)
                {
                    using var font = new SKFont(SKTypeface.Default, 10);
                    using var paint = new SKPaint { Color = SKColors.DimGray, IsAntialias = true };
                    var name = Path.GetFileName(filePaths[i]);
                    canvas.DrawText(Truncate(name, (int)(cellW / 7)), cell.Left + 4, cell.Bottom + 12, font, paint);
                }
            }
            result.Add(canvasBitmap.Copy());
        }
        return result;
    }

    /// <summary>多图拼版（PRD 7.5 / 15.8）</summary>
    private static IReadOnlyList<SKBitmap> ImposeGrid(
        ImagePrintSettings s, IReadOnlyList<SKBitmap> pages, double paperWmm, double paperHmm, double dpi,
        IReadOnlyList<string>? filePaths)
    {
        var result = new List<SKBitmap>();
        var cols = Math.Max(1, s.Columns);
        var rows = Math.Max(1, s.Rows);
        var perSheet = cols * rows;
        foreach (var chunk in pages.Chunk(perSheet))
        {
            var (w, h) = ToPx(paperWmm, paperHmm, dpi);
            using var canvasBitmap = NewPage(w, h);
            using var canvas = new SKCanvas(canvasBitmap);
            canvas.Clear(SKColors.White);
            var margin = (int)(6 / 25.4 * dpi);
            var cellW = (w - margin * 2) / cols;
            var cellH = (h - margin * 2) / rows;
            for (var i = 0; i < chunk.Length; i++)
            {
                var (col, row) = (i % cols, i / cols);
                var cell = SKRect.Create((float)(margin + col * cellW), (float)(margin + row * cellH), (float)cellW, (float)cellH);
                DrawSingle(canvas, chunk[i], cell, s);
                DrawCaption(canvas, s, filePaths?[i], cell, dpi);
            }
            result.Add(canvasBitmap.Copy());
        }
        return result;
    }

    private static void DrawSingle(SKCanvas canvas, SKBitmap src, SKRect rect, ImagePrintSettings s)
    {
        if (s.BlackWhite)
        {
            using var filtered = ApplyBinary(src);
            DrawFit(filtered, canvas, rect, s.FitMode);
        }
        else if (s.Grayscale)
        {
            using var filtered = ApplyGrayscale(src);
            DrawFit(filtered, canvas, rect, s.FitMode);
        }
        else
        {
            DrawFit(src, canvas, rect, s.FitMode);
        }

        if (s.AddBorder)
            canvas.DrawRect(rect, new SKPaint { Color = SKColors.Black, Style = SKPaintStyle.Stroke, StrokeWidth = 1 });
    }

    private static void DrawFit(SKBitmap src, SKCanvas canvas, SKRect rect, ImageFitMode mode)
    {
        if (src == null) return;
        var dest = mode switch
        {
            ImageFitMode.FillCrop => FillCrop(src.Width, src.Height, rect),
            ImageFitMode.ActualSize => CenterRect(src.Width, src.Height, rect, 1),
            _ => CenterRect(src.Width, src.Height, rect, Math.Min(rect.Width / src.Width, rect.Height / src.Height)),
        };
        using var paint = new SKPaint { IsAntialias = true, FilterQuality = SKFilterQuality.High };
        canvas.DrawBitmap(src, dest, paint);
    }

    private static void DrawCaption(SKCanvas canvas, ImagePrintSettings s, string? path, SKRect rect, double dpi)
    {
        using var font = new SKFont(SKTypeface.Default, 10);
        using var paint = new SKPaint { Color = SKColors.DimGray, IsAntialias = true };
        var y = rect.Bottom - 4;
        if (s.PrintFileName && !string.IsNullOrEmpty(path))
        {
            canvas.DrawText(Truncate(Path.GetFileName(path), 60), rect.Left + 4, y, font, paint);
        }
        if (s.PrintDateTime && path != null && File.Exists(path))
        {
            var time = File.GetLastWriteTime(path).ToString("yyyy-MM-dd HH:mm");
            var w = font.MeasureText(time);
            canvas.DrawText(time, rect.Right - w - 4, y, font, paint);
        }
    }

    private static SKRect FillCrop(int sw, int sh, SKRect rect)
    {
        var scale = Math.Max(rect.Width / sw, rect.Height / sh);
        var w = sw * scale; var h = sh * scale;
        var x = rect.Left + (rect.Width - w) / 2;
        var y = rect.Top + (rect.Height - h) / 2;
        return SKRect.Create((float)x, (float)y, (float)w, (float)h);
    }

    private static SKRect CenterRect(int sw, int sh, SKRect rect, double scale)
    {
        var w = sw * scale; var h = sh * scale;
        var x = rect.Left + (rect.Width - w) / 2;
        var y = rect.Top + (rect.Height - h) / 2;
        return SKRect.Create((float)x, (float)y, (float)w, (float)h);
    }

    private static SKBitmap ApplyGrayscale(SKBitmap src)
    {
        var matrix = new float[]
        {
            0.2126f, 0.7152f, 0.0722f, 0, 0,
            0.2126f, 0.7152f, 0.0722f, 0, 0,
            0.2126f, 0.7152f, 0.0722f, 0, 0,
            0, 0, 0, 1, 0,
        };
        using var filter = SKColorFilter.CreateColorMatrix(matrix);
        using var paint = new SKPaint { ColorFilter = filter };
        using var surface = SKSurface.Create(new SKImageInfo(src.Width, src.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
        var canvas = surface.Canvas;
        canvas.DrawBitmap(src, 0, 0, paint);
        return SKBitmap.FromImage(surface.Snapshot());
    }

    private static SKBitmap ApplyBinary(SKBitmap src)
    {
        using var gray = ApplyGrayscale(src);
        using var bmp = new SKBitmap(new SKImageInfo(src.Width, src.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
        for (var y = 0; y < src.Height; y++)
        {
            for (var x = 0; x < src.Width; x++)
            {
                var c = gray.GetPixel(x, y);
                var v = (byte)((c.Red * 299 + c.Green * 587 + c.Blue * 114) / 1000 < 128 ? 0 : 255);
                bmp.SetPixel(x, y, new SKColor(v, v, v, 255));
            }
        }
        return bmp.Copy();
    }

    private static SKBitmap NewPage(int w, int h) => new(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Opaque));

    private static (int W, int H) ToPx(double wmm, double hmm, double dpi)
        => ((int)Math.Ceiling(wmm / 25.4 * dpi), (int)Math.Ceiling(hmm / 25.4 * dpi));

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..Math.Max(1, max - 1)] + "…";
}
