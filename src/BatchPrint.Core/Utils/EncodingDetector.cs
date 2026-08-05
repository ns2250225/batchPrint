using System.Text;

namespace BatchPrint.Core.Utils;

/// <summary>文本编码识别（PRD 7.6：UTF-8 / UTF-16 / GBK / GB2312 / Big5 / ANSI）</summary>
public static class EncodingDetector
{
    public static Encoding Detect(byte[] data)
    {
        if (data.Length == 0) return Encoding.UTF8;

        // BOM 检测
        if (data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF) return Encoding.UTF8;
        if (data.Length >= 2 && data[0] == 0xFF && data[1] == 0xFE) return Encoding.Unicode;          // UTF-16 LE
        if (data.Length >= 2 && data[0] == 0xFE && data[1] == 0xFF) return Encoding.BigEndianUnicode; // UTF-16 BE
        if (data.Length >= 4 && data[0] == 0x00 && data[1] == 0x00 && data[2] == 0xFE && data[3] == 0xFF) return Encoding.UTF32;

        // 严格 UTF-8 校验（无 BOM）
        if (IsValidUtf8(data)) return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

        // 尝试 GBK（若可解码则优先，中文环境默认 GBK/GB2312）
        try
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            var gbk = Encoding.GetEncoding("GBK");
            var check = gbk.GetString(data);
            // GBK 能解码几乎所有字节序列，作为非 UTF-8 时的默认候选
            if (check.Any(ch => ch >= 0x4E00 && ch <= 0x9FFF))
                return gbk;
            return gbk;
        }
        catch
        {
            return Encoding.Default;
        }
    }

    public static bool IsValidUtf8(byte[] data)
    {
        var i = 0;
        while (i < data.Length)
        {
            var b = data[i];
            if (b < 0x80) { i++; continue; }
            int len;
            if ((b & 0xE0) == 0xC0) len = 2;
            else if ((b & 0xF0) == 0xE0) len = 3;
            else if ((b & 0xF8) == 0xF0) len = 4;
            else return false;
            if (i + len > data.Length) return false;
            for (var j = 1; j < len; j++)
                if ((data[i + j] & 0xC0) != 0x80) return false;
            i += len;
        }
        return true;
    }

    /// <summary>读取文本内容并返回实际编码名</summary>
    public static string ReadText(string path, out string content)
    {
        var data = File.ReadAllBytes(path);
        var enc = Detect(data);
        content = enc.GetString(data);
        return enc.WebName;
    }
}
