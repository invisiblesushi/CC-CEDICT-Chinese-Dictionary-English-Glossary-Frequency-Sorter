using System.Text.RegularExpressions;

namespace Chinese_Dictionary_English_glossary_frequency_sorter.ProperNouns;

/// <summary>
/// Display clean-up for CC-CEDICT references inside a gloss (spec 5.1 step 7): "廣東省|广东省[Guang3 dong1 Sheng3]"
/// becomes "广东省", and "深圳市[Shen1 zhen4 Shi4]" becomes "深圳市". This also removes the '|' inside
/// references that clashes with the database's '|' separator (bug B12).
/// </summary>
public static partial class GlossCleaner
{
    [GeneratedRegex(@"([^\s\[\]|/,;:()]+)\|([^\s\[\]|/,;:()]+)\[[^\]]+\]")]
    private static partial Regex TraditionalSimplifiedReference();

    [GeneratedRegex(@"([^\s\[\]|/,;:()]+)\[[^\]]+\]")]
    private static partial Regex SimplifiedReference();

    [GeneratedRegex(@"\s*\((?:short name|abbr\.?)[^)]*\)", RegexOptions.IgnoreCase)]
    private static partial Regex ShortNameNote();

    [GeneratedRegex(@"[\u3400-\u9FFF\uF900-\uFAFF]|[\uD840-\uD87F][\uDC00-\uDFFF]")]
    private static partial Regex ChineseCharacter();

    public static string CleanReferences(string gloss) =>
        SimplifiedReference().Replace(TraditionalSimplifiedReference().Replace(gloss, "$2"), "$1");

    /// <summary>For place descriptions: no "(short name 京)" and no Chinese left ("in Guangdong Province 广东省" → "in Guangdong Province").</summary>
    public static string CleanPlaceDescription(string description)
    {
        var text = ShortNameNote().Replace(CleanReferences(description), string.Empty);
        // Drop Chinese names that repeat the English one just before them ("Guangdong Province 广东省",
        // "Changzhou city 常州市"); keep the rest ("formerly 台北县" has no English to fall back on).
        text = Regex.Replace(text, @"(?<=[A-Z][\p{L}'’\-]*(?:\s+[a-z]+)?)\s+(?:[\u3400-\u9FFF\uF900-\uFAFF]|[\uD840-\uD87F][\uDC00-\uDFFF])+", string.Empty);
        return Regex.Replace(text, @"\s{2,}", " ").Trim().TrimEnd(',').Trim();
    }

    public static bool HasChinese(string text) => ChineseCharacter().IsMatch(text);
}
