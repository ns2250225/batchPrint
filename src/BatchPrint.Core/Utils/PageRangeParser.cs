using System.Text.RegularExpressions;
using BatchPrint.Core.Enums;

namespace BatchPrint.Core.Utils;

/// <summary>页码范围解析（PRD 15.2）</summary>
public static partial class PageRangeParser
{
    [GeneratedRegex(@"^\s*([0-9]+(?:\s*-\s*[0-9]+)?)(?:\s*,\s*([0-9]+(?:\s*-\s*[0-9]+)?))*\s*$")]
    private static partial Regex RangeRegex();

    /// <summary>将 "1-3,7,9-12" 解析为页序号列表（1 起）</summary>
    public static IReadOnlyList<int> Parse(string? range, int pageCount)
    {
        if (string.IsNullOrWhiteSpace(range) || range.Trim().Equals("all", StringComparison.OrdinalIgnoreCase))
            return Enumerable.Range(1, Math.Max(0, pageCount)).ToList();

        if (range.Trim().Equals("odd", StringComparison.OrdinalIgnoreCase))
            return Enumerable.Range(1, Math.Max(0, pageCount)).Where(p => p % 2 == 1).ToList();

        if (range.Trim().Equals("even", StringComparison.OrdinalIgnoreCase))
            return Enumerable.Range(1, Math.Max(0, pageCount)).Where(p => p % 2 == 0).ToList();

        if (range.Trim().Equals("reverse", StringComparison.OrdinalIgnoreCase))
            return Enumerable.Range(1, Math.Max(0, pageCount)).Reverse().ToList();

        if (!RangeRegex().IsMatch(range))
            throw new FormatException($"无效的页码范围格式：{range}，示例：1-5 / 1,3,5 / 1-3,7,9-12");

        var pages = new HashSet<int>();
        foreach (var part in range.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (part.Contains('-'))
            {
                var seg = part.Split('-', StringSplitOptions.TrimEntries);
                if (!int.TryParse(seg[0], out var start) || !int.TryParse(seg[1], out var end) || start < 1 || end < start)
                    throw new FormatException($"无效的页码范围：{part}");
                for (var p = start; p <= end; p++) pages.Add(p);
            }
            else
            {
                if (!int.TryParse(part, out var single) || single < 1)
                    throw new FormatException($"无效的页码：{part}");
                pages.Add(single);
            }
        }

        var result = pages.Where(p => p <= pageCount).OrderBy(p => p).ToList();
        if (result.Count == 0)
            throw new FormatException($"页码范围超出文档页数（共 {pageCount} 页）：{range}");
        return result;
    }

    /// <summary>校验范围格式是否合法（不依赖页数）</summary>
    public static bool IsValidFormat(string? range)
    {
        if (string.IsNullOrWhiteSpace(range)) return true;
        var t = range.Trim();
        if (t.Equals("all", StringComparison.OrdinalIgnoreCase) ||
            t.Equals("odd", StringComparison.OrdinalIgnoreCase) ||
            t.Equals("even", StringComparison.OrdinalIgnoreCase) ||
            t.Equals("reverse", StringComparison.OrdinalIgnoreCase)) return true;
        return RangeRegex().IsMatch(t);
    }

    /// <summary>获取页码范围对应的 PageRangeKind</summary>
    public static PageRangeKind ToKind(string? range)
    {
        if (string.IsNullOrWhiteSpace(range)) return PageRangeKind.All;
        return range.Trim().ToLowerInvariant() switch
        {
            "all" => PageRangeKind.All,
            "current" => PageRangeKind.Current,
            "odd" => PageRangeKind.Odd,
            "even" => PageRangeKind.Even,
            "reverse" => PageRangeKind.Reverse,
            _ => PageRangeKind.Custom,
        };
    }
}
