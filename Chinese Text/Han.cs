namespace ChineseTools;

/// <summary>Which characters count as Chinese (Han) characters.</summary>
public static class Han
{
    /// <summary>CJK ideographs, including extension A and compatibility ideographs (one UTF-16 unit).</summary>
    public static bool IsHan(char c) => c is >= '\u3400' and <= '\u9fff' or >= '\uf900' and <= '\ufaff' || char.IsSurrogate(c);
}
