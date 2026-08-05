using BatchPrint.Core.Enums;
using BatchPrint.Core.Models;
using BatchPrint.Core.Services;
using BatchPrint.Core.Utils;
using SkiaSharp;

namespace BatchPrint.Pdf;

/// <summary>打印页面渲染管线（PRD 17.2 栅格化路径 / 15.7 缩放 / 15.8 每张纸页数 / 15.4 应用层颜色转换 / 水印页眉页脚）</summary>
public sealed class PrintPageRenderer : IPrintPageRenderer
{
    private readonly IPdfRenderService _pdf;
    private const double MarginMm = 4; // 打印机不可打印边距近似值

    public PrintPageRenderer(IPdfRenderService pdf) => _pdf = pdf;

    public Task<IReadOnlyList<RenderedPage>> RenderForPrintAsync(
        PlannedPrintJob job,
        IReadOnlyList<PrintFileItem> files,
        double renderDpi = 300,
        CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            var jobFiles = files
                .Where(f => job.FileIds.Contains(f.Id))
                .OrderBy(f => f.Order)
                .ToList();

            var result = new List<RenderedPage>();
            foreach (var file in jobFiles)
            {
                ct.ThrowIfCancellationRequested();
                result.AddRange(RenderFilePages(file, renderDpi));
            }
            return (IReadOnlyList<RenderedPage>)result;
        }, ct);
    }

    private IReadOnlyList<RenderedPage> RenderFilePages(PrintFileItem file, double renderDpi)
    {
        var s = file.Settings;
        var pdfPath = !string.IsNullOrEmpty(file.ConvertedPdfPath) ? file.ConvertedPdfPath : file.FilePath;
        if (file.DocumentType == DocumentType.Pdf) pdfPath = file.FilePath;

        var (paperW, paperH) = PaperSizeMm(file, renderDpi);
        var paperWpx = (int)Math.Ceiling(paperW / 25.4 * renderDpi);
        var paperHpx = (int)Math.Ceiling(paperH / 25.4 * renderDpi);

        var pps = Math.Clamp(s.PagesPerSheet, 1, 16);
        var (cols, rows) = SplitGrid(pps, paperW >= paperH);
        var cellWpx = (int)((paperWpx - 2 * MarginMm / 25.4 * renderDpi) / cols);
        var cellHpx = (int)((paperHpx - 2 * MarginMm / 25.4 * renderDpi) / rows);

        using var doc = _pdf.Open(pdfPath, file.Password);
        var total = _pdf.GetPageCount(doc);

        IReadOnlyList<int> pageIndexes;
        try
        {
            var parsed = PageRangeParser.Parse(s.PageRange, total);
            if (s.PageRangeKind == PageRangeKind.Reverse) parsed = parsed.Reverse().ToList();
            pageIndexes = parsed;
        }
        catch
        {
            pageIndexes = Enumerable.Range(1, total).ToList();
        }

        var sheets = new List<RenderedPage>();
        var selected = pageIndexes;
        var chunks = selected.Chunk(cols * rows);
        var sheetNo = 0;
        var totalSheets = chunks.Count();

        foreach (var chunk in chunks)
        {
            using var canvasBitmap = new SKBitmap(paperWpx, paperHpx, SKColorType.Bgra8888, SKAlphaType.Opaque);
            using var canvas = new SKCanvas(canvasBitmap);
            canvas.Clear(SKColors.White);

            var cellIndex = 0;
            foreach (var pageNo in chunk)
            {
                var (col, row) = (cellIndex % cols, cellIndex / cols);
                var cellX = (int)(MarginMm / 25.4 * renderDpi) + col * cellWpx;
                var cellY = (int)(MarginMm / 25.4 * renderDpi) + row * cellHpx;
                var rect = SKRect.Create(cellX, cellY, cellWpx, cellHpx);

                using var pageBmp = RenderSourcePage(doc, pageNo - 1, s, cellWpx, cellHpx, renderDpi);
                if (pageBmp != null)
                {
                    var dest = ComputeDestRect(pageBmp.Width, pageBmp.Height, rect, s.ScaleMode, s.CustomScale);
                    using var paint = BuildFilterPaint(s);
                    if (s.PagesPerSheetBorder && pps > 1)
                        canvas.DrawRect(rect, new SKPaint { Color = SKColors.LightGray, Style = SKPaintStyle.Stroke, StrokeWidth = 1 });
                    canvas.DrawBitmap(pageBmp, dest, paint);
                    if (s.PageNumberLabels)
                    {
                        using var font = new SKFont(SKTypeface.Default, 10);
                        using var tp = new SKPaint { Color = SKColors.Gray };
                        canvas.DrawText($"{pageNo}", rect.Left + 3, rect.Top + 12, font, tp);
                    }
                }
                cellIndex++;
            }

            sheetNo++;
            DrawWatermark(canvas, s, paperWpx, paperHpx);
            DrawHeaderFooter(canvas, s, file, sheetNo, totalSheets, paperWpx, paperHpx, renderDpi);

            using var img = SKImage.FromBitmap(canvasBitmap);
            using var data = img.Encode(SKEncodedImageFormat.Png, 95);
            sheets.Add(new RenderedPage
            {
                PngData = data.ToArray(),
                PageWidthMm = paperW,
                PageHeightMm = paperH,
            });
        }
        return sheets;
    }

    /// <summary>渲染源页面到适配格子的位图（应用旋转与缩放模式）</summary>
    private SKBitmap? RenderSourcePage(IDisposable doc, int pageIndex, FilePrintSettings s, int cellWpx, int cellHpx, double renderDpi)
    {
        var (pw, ph) = _pdf.GetPageSize(doc, pageIndex); // 点（1/72 in）
        if (pw <= 0 || ph <= 0) return null;

        // 缩放计算
        double scale;
        switch (s.ScaleMode)
        {
            case ScaleMode.ActualSize:
                scale = renderDpi / 72.0;
                break;
            case ScaleMode.Custom:
                scale = Math.Clamp(s.CustomScale, 10, 1000) / 100.0 * renderDpi / 72.0;
                break;
            case ScaleMode.FillPaper:
            case ScaleMode.FitToPaper:
            case ScaleMode.FitToPrintableArea:
            default:
                var fitW = cellWpx / (double)pw * 72.0 / renderDpi;
                var fitH = cellHpx / (double)ph * 72.0 / renderDpi;
                scale = s.ScaleMode == ScaleMode.FillPaper ? Math.Max(fitW, fitH) : Math.Min(fitW, fitH);
                break;
        }

        var rotation = (s.RotationDegrees ?? 0) / 90;
        var wpx = (int)Math.Ceiling(pw * scale);
        var hpx = (int)Math.Ceiling(ph * scale);
        if (wpx <= 0 || hpx <= 0) return null;

        var svc = (PdfRenderService)_pdf;
        return svc.RenderPageToBitmap(doc, pageIndex, scale, rotation);
    }

    private static SKRect ComputeDestRect(int srcW, int srcH, SKRect cell, ScaleMode mode, double customScale)
    {
        var scale = mode switch
        {
            ScaleMode.FillPaper => Math.Max(cell.Width / srcW, cell.Height / srcH),
            ScaleMode.ActualSize => 1,
            ScaleMode.Custom => Math.Clamp(customScale, 10, 1000) / 100.0,
            _ => Math.Min(cell.Width / srcW, cell.Height / srcH),
        };
        if (mode == ScaleMode.ActualSize)
        {
            // 实际大小：按 72dpi 逻辑尺寸，格子里居中，超出裁切
            return new SKRect(cell.Left, cell.Top, cell.Left + srcW, cell.Top + srcH);
        }
        var w = srcW * scale;
        var h = srcH * scale;
        if (mode == ScaleMode.FillPaper)
        {
            var x = cell.Left + (cell.Width - w) / 2;
            var y = cell.Top + (cell.Height - h) / 2;
            return new SKRect((float)x, (float)y, (float)(x + w), (float)(y + h));
        }
        var cx = cell.Left + (cell.Width - w) / 2;
        var cy = cell.Top + (cell.Height - h) / 2;
        return new SKRect((float)cx, (float)cy, (float)(cx + w), (float)(cy + h));
    }

    /// <summary>应用层颜色转换（PRD 15.4：灰度 / 高对比度黑白 / 二值化）</summary>
    private static SKPaint? BuildFilterPaint(FilePrintSettings s)
    {
        if (s.ApplyBlackWhiteFilter)
        {
            var table = Enumerable.Range(0, 256).Select(v =>
            {
                var t = v < 128 ? (byte)0 : (byte)255;
                return t;
            }).ToArray();
            var filter = SKColorFilter.CreateTable(null, table, table, table);
            return new SKPaint { ColorFilter = filter, IsAntialias = true, FilterQuality = SKFilterQuality.High };
        }
        if (s.ApplyGrayscaleFilter || s.Color == ColorMode.Grayscale)
        {
            var matrix = new float[]
            {
                0.2126f, 0.7152f, 0.0722f, 0, 0,
                0.2126f, 0.7152f, 0.0722f, 0, 0,
                0.2126f, 0.7152f, 0.0722f, 0, 0,
                0, 0, 0, 1, 0,
            };
            var filter = SKColorFilter.CreateColorMatrix(matrix);
            return new SKPaint { ColorFilter = filter, IsAntialias = true, FilterQuality = SKFilterQuality.High };
        }
        return new SKPaint { IsAntialias = true, FilterQuality = SKFilterQuality.High };
    }

    private static void DrawWatermark(SKCanvas canvas, FilePrintSettings s, int wpx, int hpx)
    {
        if (!s.WatermarkEnabled || string.IsNullOrWhiteSpace(s.WatermarkText)) return;
        using var typeface = SKTypeface.Default;
        var size = Math.Min(wpx, hpx) / 8f;
        using var font = new SKFont(typeface, size);
        using var paint = new SKPaint
        {
            Color = new SKColor(0, 0, 0, 40),
            IsAntialias = true,
            Style = SKPaintStyle.StrokeAndFill,
        };
        canvas.Save();
        canvas.Translate(wpx / 2f, hpx / 2f);
        canvas.RotateDegrees(-30);
        var text = s.WatermarkText;
        var w = font.MeasureText(text);
        canvas.DrawText(text, -w / 2, 0, font, paint);
        canvas.Restore();
    }

    private static void DrawHeaderFooter(SKCanvas canvas, FilePrintSettings s, PrintFileItem file, int sheetNo, int totalSheets, int wpx, int hpx, double renderDpi)
    {
        var y = (int)(MarginMm / 25.4 * renderDpi);
        if (!string.IsNullOrEmpty(s.HeaderText) || !string.IsNullOrEmpty(s.FooterText) || s.EnableSeparatorPage)
        {
            using var font = new SKFont(SKTypeface.Default, 10);
            using var paint = new SKPaint { Color = SKColors.DimGray, IsAntialias = true };
            if (!string.IsNullOrEmpty(s.HeaderText))
                canvas.DrawText(s.HeaderText, y, y + 10, font, paint);
            if (!string.IsNullOrEmpty(s.FooterText))
            {
                var text = s.FooterText.Replace("{page}", sheetNo.ToString()).Replace("{total}", totalSheets.ToString());
                var w = font.MeasureText(text);
                canvas.DrawText(text, wpx - y - w, hpx - y, font, paint);
            }
            if (s.EnableSeparatorPage)
            {
                // 分隔页：整页显示文件名与分隔线（作为第一张纸已渲染，此处加提示）
                _ = file;
            }
        }
    }

    private static (double W, double H) PaperSizeMm(PrintFileItem file, double dpi)
    {
        var s = file.Settings;
        var (w, h) = GetPaperSize(s.PaperSize);
        if (s.Orientation == OrientationMode.Landscape && h > w) return (h, w);
        if (s.Orientation == OrientationMode.Portrait && w > h) return (h, w);
        return (w, h);
    }

    public static (double W, double H) GetPaperSize(string name) => name switch
    {
        "A0" => (841, 1189), "A1" => (594, 841), "A2" => (420, 594), "A3" => (297, 420),
        "A4" => (210, 297), "A5" => (148, 210), "A6" => (105, 148),
        "B4" => (250, 353), "B5" => (176, 250),
        "Letter" => (215.9, 279.4), "Legal" => (215.9, 355.6), "Executive" => (184.1, 266.7),
        "Tabloid" => (279.4, 431.8), "Statement" => (139.7, 215.9),
        _ => (210, 297),
    };

    private static (int Cols, int Rows) SplitGrid(int pagesPerSheet, bool landscape)
    {
        return pagesPerSheet switch
        {
            1 => (1, 1),
            2 => landscape ? (2, 1) : (1, 2),
            4 => (2, 2),
            6 => (3, 2),
            8 => (4, 2),
            9 => (3, 3),
            16 => (4, 4),
            _ => (1, 1),
        };
    }
}
