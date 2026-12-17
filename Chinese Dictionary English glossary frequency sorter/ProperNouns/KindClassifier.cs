using System.Text.RegularExpressions;
using Chinese_Dictionary_English_glossary_frequency_sorter.Models;

namespace Chinese_Dictionary_English_glossary_frequency_sorter.ProperNouns;

/// <summary>
/// Sorts words into common words, surnames, places and other names (spec 5.4). CC-CEDICT writes
/// the pinyin of names with a capital letter (Shen1 zhen4), so that decides proper noun or not.
/// </summary>
public static partial class KindClassifier
{
    [GeneratedRegex(@"\b(municipality|province|city|county|district|prefecture|capital of|capital|special administrative region|autonomous region|town|township|village|river|lake|mountain|island|country|kingdom|republic|state of|region|Taiwan)\b", RegexOptions.IgnoreCase)]
    private static partial Regex PlacePattern();

    public static string Classify(CedictEntry entry)
    {
        if (!IsProperNoun(entry))
            return WordKind.Common;
        if (entry.Definitions.Any(d => d.StartsWith("surname", StringComparison.OrdinalIgnoreCase)))
            return WordKind.Surname;
        // Country names are often a bare English name ("France"), but end in 国 (法国, 美国).
        if (entry.Definitions.Any(d => PlacePattern().IsMatch(d)) || (entry.Simplified.Length > 1 && entry.Simplified.EndsWith('国')))
            return WordKind.Place;
        return WordKind.Name;
    }

    /// <summary>
    /// Every reading starts with a capital letter, as CC-CEDICT writes names. A word with a common reading as
    /// well (陈 chén "old" and Chén the surname) counts as common; so do words that begin with a Latin letter (G友).
    /// </summary>
    public static bool IsProperNoun(CedictEntry entry) =>
        entry.PinyinNumbered.Length > 0
        && !char.IsAsciiLetter(entry.Simplified.FirstOrDefault())
        && entry.PinyinNumbered.Split('|').All(reading => reading.Length > 0 && char.IsUpper(reading[0]));

    public static CedictEntry WithKind(CedictEntry entry, string kind, IReadOnlyList<string>? definitions = null) => new()
    {
        Simplified = entry.Simplified,
        Traditional = entry.Traditional,
        Pinyin = entry.Pinyin,
        PinyinNumbered = entry.PinyinNumbered,
        Definitions = definitions ?? entry.Definitions,
        Kind = kind,
    };
}
