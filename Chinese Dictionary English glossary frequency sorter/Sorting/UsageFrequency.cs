using System.Text;
using System.Text.RegularExpressions;
using Chinese_Dictionary_English_glossary_frequency_sorter.Models;

namespace Chinese_Dictionary_English_glossary_frequency_sorter.Sorting;

/// <summary>
/// How much a Traditional form is used, for choosing which row a Simplified form leads to (了 → the particle
/// 了, not 瞭; 发 → 發, not 髮; bugs B8/B13). With a frequency list (rime-essay: word, tab, weight) it is the
/// total weight of the words containing the form; without one, the number of CC-CEDICT words using it.
/// </summary>
public sealed partial class UsageFrequency
{
    private readonly Dictionary<string, long> _byCharacter = new(StringComparer.Ordinal);
    private readonly Dictionary<string, long> _byWord = new(StringComparer.Ordinal);

    public string Source { get; private init; } = string.Empty;

    [GeneratedRegex(@"^(?:old |unofficial |archaic )?variant of ")]
    private static partial Regex VariantGloss();

    public static UsageFrequency Load(string? essayPath, IReadOnlyList<CedictEntry> entries)
    {
        if (essayPath is not null && File.Exists(essayPath))
        {
            var frequency = new UsageFrequency { Source = $"word frequencies from {Path.GetFileName(essayPath)}" };
            foreach (var line in File.ReadLines(essayPath, Encoding.UTF8))
            {
                var tab = line.IndexOf('\t');
                if (tab <= 0 || !long.TryParse(line.AsSpan(tab + 1).Trim(), out var weight)) continue;
                var word = line[..tab];
                frequency._byWord[word] = frequency._byWord.GetValueOrDefault(word) + weight;
                foreach (var character in TextElements(word).Distinct())
                    frequency._byCharacter[character] = frequency._byCharacter.GetValueOrDefault(character) + weight;
            }
            return frequency;
        }

        // No list: count the common (not name, not variant) CC-CEDICT words that use each character.
        var counts = new UsageFrequency { Source = "CC-CEDICT word counts (no frequency list found)" };
        foreach (var entry in entries)
        {
            if (KindClassifierShim.IsName(entry) || entry.Definitions.All(d => VariantGloss().IsMatch(d))) continue;
            foreach (var character in TextElements(entry.Traditional).Distinct())
                counts._byCharacter[character] = counts._byCharacter.GetValueOrDefault(character) + 1;
            counts._byWord[entry.Traditional] = counts._byWord.GetValueOrDefault(entry.Traditional) + 1;
        }
        return counts;
    }

    /// <summary>Usage of a Traditional form: a single character's total, or a word's own weight.</summary>
    public long Of(string traditional) =>
        TextElements(traditional).Take(2).Count() == 1
            ? _byCharacter.GetValueOrDefault(traditional)
            : _byWord.GetValueOrDefault(traditional);

    public static bool IsVariantOnly(CedictEntry entry) => entry.Definitions.All(d => VariantGloss().IsMatch(d));

    private readonly Dictionary<(string Simplified, string Traditional), string> _variantTargets = new();

    /// <summary>
    /// Remembers what each variant row points to ("variant of 裡|里[li3]" → 裡). Call with the entries
    /// before references are cleaned, while the Traditional form is still in the gloss.
    /// </summary>
    public void LearnVariantTargets(IEnumerable<CedictEntry> rawEntries)
    {
        foreach (var entry in rawEntries)
        {
            var match = Regex.Match(entry.Definitions.FirstOrDefault() ?? string.Empty,
                @"variant of (?:(?<trad>[^\s\[\]|,;]+)\|)?(?<simp>[^\s\[\]|,;]+)");
            if (match.Success)
                _variantTargets[(entry.Simplified, entry.Traditional)] =
                    match.Groups["trad"].Success ? match.Groups["trad"].Value : match.Groups["simp"].Value;
        }
    }

    /// <summary>"variant of 裡" → 裡: where a variant row's usage should count.</summary>
    public string? VariantTarget(CedictEntry entry) =>
        _variantTargets.GetValueOrDefault((entry.Simplified, entry.Traditional));

    private static IEnumerable<string> TextElements(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length) yield return text.Substring(i++, 2);
            else yield return text[i].ToString();
        }
    }

    /// <summary>Same rule as ProperNouns.KindClassifier.IsProperNoun, without a project-folder dependency loop.</summary>
    private static class KindClassifierShim
    {
        public static bool IsName(CedictEntry entry) =>
            entry.PinyinNumbered.Length > 0 && entry.PinyinNumbered.Split('|').All(r => r.Length > 0 && char.IsUpper(r[0]));
    }
}
