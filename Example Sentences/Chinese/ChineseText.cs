namespace Example_Sentences.Chinese;

public static class ChineseText
{
    /// <summary>A Chinese character (CJK Unified Ideographs, Extension A, compatibility ideographs).</summary>
    public static bool IsHan(char c) =>
        c is >= '\u4E00' and <= '\u9FFF' or >= '\u3400' and <= '\u4DBF' or >= '\uF900' and <= '\uFAFF';

    /// <summary>Counts Chinese characters; surrogate pairs (rare characters) count once.</summary>
    public static int CountHan(string text)
    {
        var count = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (IsHan(text[i])) count++;
            else if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length) { count++; i++; }
        }
        return count;
    }

    public static bool IsLatinLetter(char c) => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= 'Ａ' and <= 'Ｚ' or >= 'ａ' and <= 'ｚ';

    public static bool HasHan(string text) => text.Any(IsHan) || text.Any(char.IsHighSurrogate);
}
