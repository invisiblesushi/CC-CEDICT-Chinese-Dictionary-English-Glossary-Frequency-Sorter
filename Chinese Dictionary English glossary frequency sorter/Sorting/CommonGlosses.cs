using System.Text;
using Chinese_Dictionary_English_glossary_frequency_sorter.Models;

namespace Chinese_Dictionary_English_glossary_frequency_sorter.Sorting;

/// <summary>
/// Hand-picked learner meanings for the most common characters (Sorting/Data/common-glosses.tsv): a short
/// form for under a keyboard candidate (在 → "at; in") and which CC-CEDICT meaning to list first
/// (住 → "to live", not "to stop"). Fixes bug B14 for these words without inventing meanings.
/// </summary>
public static class CommonGlosses
{
    private static readonly Lazy<Dictionary<string, (string Short, string First)>> Rules = new(Load);

    public static string FilePath => Path.Combine(AppContext.BaseDirectory, "Sorting", "Data", "common-glosses.tsv");

    public static int Count => Rules.Value.Count;

    /// <summary>The local AI's answers (see <see cref="AiGlosses"/>), used for words without a hand-picked rule.</summary>
    public static Dictionary<string, (string BestSense, string Short)> AiAnswers { get; set; } = new();

    /// <summary>The short meaning for under a candidate, or "" if this word has none.</summary>
    public static string ShortFor(CedictEntry entry)
    {
        if (entry.Simplified.Length == 0) return string.Empty;
        if (Rules.Value.TryGetValue(entry.Simplified, out var rule)) return rule.Short;
        return AiAnswers.TryGetValue(entry.Simplified, out var ai) ? ai.Short : string.Empty;
    }

    /// <summary>[sorted] with the chosen meaning moved to the front.</summary>
    public static IReadOnlyList<string> Order(CedictEntry entry, IReadOnlyList<string> sorted)
    {
        if (entry.Simplified.Length == 0)
            return sorted;
        string first;
        if (Rules.Value.TryGetValue(entry.Simplified, out var rule)) first = rule.First;
        else if (AiAnswers.TryGetValue(entry.Simplified, out var ai)) first = ai.BestSense;
        else return sorted;
        if (first.Length == 0)
            return sorted;
        var index = IndexOfFirst(sorted, first);
        if (index <= 0)
            return sorted;
        var result = sorted.ToList();
        var chosen = result[index];
        result.RemoveAt(index);
        result.Insert(0, chosen);
        return result;
    }

    /// <summary>Rules whose "first" text matches none of the word's meanings (for checking the data file).</summary>
    public static IEnumerable<string> Unmatched(IEnumerable<CedictEntry> mainRows)
    {
        var bySimplified = mainRows.Where(e => e.Simplified.Length > 0).ToDictionary(e => e.Simplified);
        foreach (var (word, rule) in Rules.Value)
        {
            if (!bySimplified.TryGetValue(word, out var entry))
                yield return $"{word}: not in the dictionary";
            else if (rule.First.Length > 0 && IndexOfFirst(entry.Definitions, rule.First) < 0)
                yield return $"{word}: no meaning contains \"{rule.First}\"";
        }
    }

    private static int IndexOfFirst(IReadOnlyList<string> glosses, string text)
    {
        static string Plain(string s) => string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var plain = Plain(text);
        for (var i = 0; i < glosses.Count; i++)
            if (Plain(glosses[i]).Equals(plain, StringComparison.OrdinalIgnoreCase))
                return i;
        for (var i = 0; i < glosses.Count; i++)
            if (glosses[i].Contains(text, StringComparison.OrdinalIgnoreCase))
                return i;
        return -1;
    }

    private static Dictionary<string, (string Short, string First)> Load()
    {
        var rules = new Dictionary<string, (string, string)>(StringComparer.Ordinal);
        if (!File.Exists(FilePath))
            return rules;
        foreach (var line in File.ReadLines(FilePath, Encoding.UTF8))
        {
            if (line.Length == 0 || line[0] == '#') continue;
            var fields = line.Split('\t');
            if (fields.Length < 2 || fields[0].Length == 0) continue;
            rules.TryAdd(fields[0].Trim(), (fields[1].Trim(), fields.Length > 2 ? fields[2].Trim() : string.Empty));
        }
        return rules;
    }
}
