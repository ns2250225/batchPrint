using System.IO;
using BatchPrint.Core.Enums;
using BatchPrint.Core.Models;
using BatchPrint.Core.Text;
using SkiaSharp;

namespace BatchPrint.Pdf;

/// <summary>用 SkiaSharp 生成 PDF（图片页面、TXT 排版页面），供转换服务使用（PRD 7.5 / 7.6）</summary>
public static class SkiaPdfBuilder
{
    /// <summary>把位图页面写入 PDF。页面尺寸由调用方给定（毫米）。</summary>
    public static string CreatePdfFromBitmaps(string outPath, IReadOnlyList<(SKBitmap Bitmap, double WidthMm, double HeightMm)> pages)
    {
        using var stream = File.Create(outPath);
        using var doc = SKDocument.CreatePdf(stream);
        foreach (var (bmp, wMm, hMm) in pages)
        {
            var wPt = wMm / 25.4 * 72.0;
            var hPt = hMm / 25.4 * 72.0;
            using var canvas = doc.BeginPage((float)wPt, (float)hPt);
            canvas.DrawBitmap(bmp, SKRect.Create(0, 0, (float)wPt, (float)hPt));
            doc.EndPage();
        }
        doc.Close();
        return outPath;
    }

    /// <summary>把文本内容排版为 PDF 页面（PRD 7.6 全部能力）</summary>
    public static string CreatePdfFromText(
        string outPath,
        string content,
        string fileName,
        TextPrintSettings settings,
        double paperWidthMm = 210,
        double paperHeightMm = 297)
    {
        var pages = TextPagination.Paginate(content, settings, paperWidthMm, paperHeightMm);
        using var stream = File.Create(outPath);
        using var doc = SKDocument.CreatePdf(stream);
        using var typeface = SKTypeface.FromFamilyName(settings.FontFamily) ?? SKTypeface.Default;
        using var titleFont = new SKFont(typeface, (float)(settings.FontSize + 2) * 4 / 3f) { Edging = SKFontEdging.SubpixelAntialias };
        using var bodyFont = new SKFont(typeface, (float)settings.FontSize * 4 / 3f) { Edging = SKFontEdging.SubpixelAntialias };
        using var boldFont = new SKFont(typeface, (float)settings.FontSize * 4 / 3f, 1f, 0f) { Edging = SKFontEdging.SubpixelAntialias };
        using var smallFont = new SKFont(typeface, 8f * 4 / 3f) { Edging = SKFontEdging.SubpixelAntialias };

        var mmToPt = 25.4 / 72.0;
        var marginPt = settings.MarginMm / mmToPt;
        var lineHeightPt = settings.FontSize * settings.LineSpacing / mmToPt;
        var usableHeightPt = paperHeightMm / mmToPt - marginPt * 2;
        var headerLines = settings.HeaderFooter ? 1 : 0;
        var footerLines = settings.HeaderFooter ? 1 : 0;
        var titleLines = settings.ShowFileNameTitle ? 1 : 0;

        foreach (var page in pages)
        {
            var wPt = paperWidthMm / mmToPt;
            var hPt = paperHeightMm / mmToPt;
            using var canvas = doc.BeginPage((float)wPt, (float)hPt);
            canvas.Clear(SKColors.White);

            var y = marginPt;

            // 标题（文件名）
            if (settings.ShowFileNameTitle)
            {
                using var paint = new SKPaint { Color = SKColors.Black, IsAntialias = true };
                canvas.DrawText(Path.GetFileName(fileName), (float)marginPt, (float)(y + titleFont.Size), titleFont, paint);
                y += titleFont.Size * 1.5f;
                canvas.DrawLine((float)marginPt, (float)y, (float)(wPt - marginPt), (float)y, new SKPaint { Color = SKColors.LightGray, StrokeWidth = 0.5f });
                y += 6;
            }

            // 页眉
            if (settings.HeaderFooter && !string.IsNullOrEmpty(page.HeaderText))
            {
                using var paint = new SKPaint { Color = SKColors.DimGray, IsAntialias = true };
                canvas.DrawText(page.HeaderText, (float)marginPt, (float)(marginPt + smallFont.Size), smallFont, paint);
            }

            // 正文行
            var lineNo = 1;
            var maxLines = (int)Math.Floor(usableHeightPt / lineHeightPt) - headerLines - footerLines - titleLines;
            if (maxLines < 1) maxLines = 1;
            foreach (var line in page.Lines.Take(maxLines))
            {
                var text = settings.LineNumbers ? $"{lineNo,4}  {line.Text}" : line.Text;
                var paint = new SKPaint
                {
                    Color = line.IsSectionTitle ? SKColors.DarkBlue : (line.IsHorizontalRule ? SKColors.Gray : SKColors.Black),
                    IsAntialias = true,
                };
                var font = line.IsSectionTitle ? boldFont : bodyFont;
                canvas.DrawText(text, (float)marginPt, (float)y, font, paint);
                y += (float)lineHeightPt;
                lineNo++;
            }

            // 页脚
            if (settings.HeaderFooter)
            {
                using var paint = new SKPaint { Color = SKColors.Gray, IsAntialias = true };
                var footer = $"- {page.PageNumber} / {page.TotalPages} -";
                var w = smallFont.MeasureText(footer);
                canvas.DrawText(footer, (float)(wPt - marginPt - w), (float)(hPt - marginPt + smallFont.Size / 2), smallFont, paint);
            }

            doc.EndPage();
        }
        doc.Close();
        return outPath;
    }
}
