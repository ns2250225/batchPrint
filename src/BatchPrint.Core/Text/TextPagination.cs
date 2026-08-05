using System.Text;
using BatchPrint.Core.Enums;
using BatchPrint.Core.Models;

namespace BatchPrint.Core.Text;

/// <summary>TXT 分页排版（PRD 7.6：自动换行、行号、页眉页脚、文件名标题、制表符宽度）</summary>
public sealed class TextPage
{
    public required int PageNumber { get; init; }
    public required int TotalPages { get; init; }
    public required string FileTitle { get; init; }
    public required IReadOnlyList<TextLine> Lines { get; init; }
    public required string HeaderText { get; init; }
    public required string FooterText { get; init; }
}

public sealed class TextLine
{
    public required string Text { get; init; }
    public required int LineNumber { get; init; }
    public bool IsSectionTitle { get; init; }  // Markdown 标题
    public bool IsHorizontalRule { get; init; }
    public bool IsListItem { get; init; }
}

/// <summary>把文本排版为页面（不依赖 UI 框架）</summary>
public static class TextPagination
{
    /// <summary>
    /// 将文本分页。
    /// </summary>
    /// <param name="content">原始文本</param>
    /// <param name="settings">TXT 打印参数</param>
    /// <param name="paperWidthMm">纸张宽（毫米）</param>
    /// <param name="paperHeightMm">纸张高（毫米）</param>
    /// <param name="fontSizePoints">字号（磅）</param>
    public static IReadOnlyList<TextPage> Paginate(
        string content,
        TextPrintSettings settings,
        double paperWidthMm = 210,
        double paperHeightMm = 297,
        double? fontSizePoints = null)
    {
        var fontSize = fontSizePoints ?? settings.FontSize;
        var marginMm = settings.MarginMm;
        var usableWidthMm = paperWidthMm - marginMm * 2;
        var usableHeightMm = paperHeightMm - marginMm * 2;

        // 估算字符宽度：中文约等于字号，ASCII 约 0.55 字号（以毫米计算）
        var mmPerPt = 25.4 / 72.0;
        var charWidthCm = fontSize * mmPerPt;
        var charsPerLine = (int)Math.Floor(usableWidthMm / charWidthCm * (settings.WordWrap ? 1.0 : 0.5));

        var headerLines = settings.HeaderFooter ? 1 : 0;   // 页眉占一行
        var footerLines = settings.HeaderFooter ? 1 : 0;   // 页脚占一行
        var titleLines = settings.ShowFileNameTitle ? 1 : 0;
        var lineHeightPt = fontSize * settings.LineSpacing;
        var linesPerPage = (int)Math.Floor(usableHeightMm / (lineHeightPt * mmPerPt)) - headerLines - footerLines - titleLines;
        if (linesPerPage < 5) linesPerPage = 5;

        // 预处理：制表符展开、Markdown 标记识别
        var rawLines = NormalizeLines(content, settings);

        // 按 charsPerLine 换行
        var wrapped = WrapLines(rawLines, charsPerLine, settings.LineNumbers ? 5 : 0);

        var pages = new List<TextPage>();
        var total = (int)Math.Ceiling(wrapped.Count / (double)linesPerPage);
        if (total == 0) total = 1;

        for (var p = 0; p < total; p++)
        {
            var start = p * linesPerPage;
            var pageLines = wrapped.Skip(start).Take(linesPerPage).ToList();
            pages.Add(new TextPage
            {
                PageNumber = p + 1,
                TotalPages = total,
                FileTitle = string.Empty, // 由渲染层提供
                Lines = pageLines.Select((l, i) => new TextLine
                {
                    Text = l.Text,
                    LineNumber = start + i + 1,
                    IsSectionTitle = l.IsSection,
                    IsHorizontalRule = l.IsRule,
                    IsListItem = l.IsListItem,
                }).ToList(),
                HeaderText = string.Empty,
                FooterText = $"- {p + 1} / {total} -",
            });
        }
        return pages;
    }

    private static List<(string Text, bool IsSection, bool IsRule, bool IsListItem)> NormalizeLines(string content, TextPrintSettings settings)
    {
        var result = new List<(string, bool, bool, bool)>();
        var tabs = new string(' ', Math.Clamp(settings.TabWidth, 1, 16));
        foreach (var raw in content.Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.Replace("\t", tabs);
            if (settings.RenderMode == TextRenderMode.Markdown)
            {
                var t = line.TrimStart();
                if (t.StartsWith("#")) result.Add((line, true, false, false));
                else if (t is "---" or "***" or "___") result.Add(("─".PadRight(Math.Max(10, line.Length), '─'), false, true, false));
                else if (t.StartsWith("- ") || t.StartsWith("* ") || t.StartsWith("+ "))
                    result.Add((line, false, false, true));
                else result.Add((line, false, false, false));
            }
            else result.Add((line, false, false, false));
        }
        return result;
    }

    private static List<(string Text, bool IsSection, bool IsRule, bool IsListItem)> WrapLines(
        List<(string Text, bool IsSection, bool IsRule, bool IsListItem)> lines,
        int charsPerLine,
        int lineNumberPad)
    {
        if (charsPerLine <= 0) return lines;
        var result = new List<(string, bool, bool, bool)>();
        foreach (var (text, isSection, isRule, isListItem) in lines)
        {
            if (text.Length <= charsPerLine)
            {
                result.Add((text, isSection, isRule, isListItem));
                continue;
            }
            var remaining = text;
            while (remaining.Length > charsPerLine)
            {
                result.Add((remaining[..charsPerLine], isSection, isRule, isListItem));
                remaining = remaining[charsPerLine..];
            }
            if (remaining.Length > 0) result.Add((remaining, isSection, isRule, isListItem));
        }
        return result;
    }

    /// <summary>检测是否为二进制（快速判断非文本文件）</summary>
    public static bool LooksBinary(byte[] data)
    {
        var sample = data.Length > 8000 ? data[..8000] : data;
        var nul = 0;
        foreach (var b in sample) if (b == 0) nul++;
        return nul > sample.Length / 100;
    }
}
