using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace BatchPrint.Core.Utils;

/// <summary>文件哈希（PRD 24.1）</summary>
public static partial class HashUtil
{
    public static string ComputeSha256(string filePath)
    {
        using var fs = File.OpenRead(filePath);
        using var sha = SHA256.Create();
        return Convert.ToHexString(sha.ComputeHash(fs)).ToLowerInvariant();
    }

    /// <summary>大文件快速哈希（前 1MB + 后 1MB + 长度）</summary>
    public static string ComputeQuickSha256(string filePath)
    {
        using var fs = File.OpenRead(filePath);
        if (fs.Length <= 2 * 1024 * 1024)
        {
            using var sha = SHA256.Create();
            return Convert.ToHexString(sha.ComputeHash(fs)).ToLowerInvariant();
        }
        using var sha2 = SHA256.Create();
        var head = new byte[1024 * 1024];
        var tail = new byte[1024 * 1024];
        fs.ReadExactly(head, 0, head.Length);
        fs.Position = fs.Length - tail.Length;
        fs.ReadExactly(tail, 0, tail.Length);
        var len = BitConverter.GetBytes(fs.Length);
        sha2.TransformBlock(head, 0, head.Length, null, 0);
        sha2.TransformBlock(tail, 0, tail.Length, null, 0);
        sha2.TransformFinalBlock(len, 0, len.Length);
        return Convert.ToHexString(sha2.Hash!).ToLowerInvariant();
    }

    [GeneratedRegex(@"\d+")]
    private static partial Regex NumberRegex();

    /// <summary>自然数字排序：文件 1, 文件 2, 文件 10（PRD 13.1）</summary>
    public static int NaturalCompare(string? a, string? b)
    {
        if (a == null || b == null) return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
        var aa = NumberRegex().Matches(a);
        var bb = NumberRegex().Matches(b);
        var ai = 0; var bi = 0;
        while (ai < aa.Count && bi < bb.Count)
        {
            var sa = a.Substring(ai == 0 ? 0 : aa[ai - 1].Index + aa[ai - 1].Length, aa[ai].Index - (ai == 0 ? 0 : aa[ai - 1].Index + aa[ai - 1].Length));
            var sb = b.Substring(bi == 0 ? 0 : bb[bi - 1].Index + bb[bi - 1].Length, bb[bi].Index - (bi == 0 ? 0 : bb[bi - 1].Index + bb[bi - 1].Length));
            var cmp = string.Compare(sa, sb, StringComparison.OrdinalIgnoreCase);
            if (cmp != 0) return cmp;
            var na = long.Parse(aa[ai].Value);
            var nb = long.Parse(bb[bi].Value);
            if (na != nb) return na.CompareTo(nb);
            ai++; bi++;
        }
        return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
    }

    public static IOrderedEnumerable<string> NaturalSort(IEnumerable<string> items)
        => items.OrderBy(x => x, Comparer<string>.Create(NaturalCompare));
}
