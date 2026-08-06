using System.Runtime.InteropServices;
using BatchPrint.Core.Enums;

namespace BatchPrint.Office;

/// <summary>WPS Office 检测（ProgID 优先——转换依赖 COM 可用性；注册表兜底）</summary>
public static class WpsDetector
{
    // WPS 文字/表格/演示 ProgID（新版 KWps/KET/KWPP，旧版 wps/et/wpp）
    public const string WordProgId = "KWps.Application";
    public const string WordProgIdLegacy = "wps.Application";
    public const string ExcelProgId = "KET.Application";
    public const string ExcelProgIdLegacy = "et.Application";
    public const string PptProgId = "KWPP.Application";
    public const string PptProgIdLegacy = "wpp.Application";

    public static bool IsWpsInstalled()
        => GetWpsType(DocumentType.Word) != null
        || GetWpsType(DocumentType.Excel) != null
        || GetWpsType(DocumentType.PowerPoint) != null;

    /// <summary>获取指定组件可用的 COM 类型（null 表示未安装/未注册）</summary>
    public static Type? GetWpsType(DocumentType type) => type switch
    {
        DocumentType.Word => GetType(WordProgId) ?? GetType(WordProgIdLegacy),
        DocumentType.Excel => GetType(ExcelProgId) ?? GetType(ExcelProgIdLegacy),
        DocumentType.PowerPoint => GetType(PptProgId) ?? GetType(PptProgIdLegacy),
        _ => null,
    };

    private static Type? GetType(string progId)
    {
        try { return Type.GetTypeFromProgID(progId); }
        catch (COMException) { return null; }
    }
}
