using System.Text.RegularExpressions;
using Chinese_Dictionary_English_glossary_frequency_sorter.Models;

namespace Chinese_Dictionary_English_glossary_frequency_sorter.ProperNouns;

/// <summary>
/// Many countries and states have only a bare English name in CC-CEDICT (挪威 "Norway"), so nothing says
/// they are places. Other place glosses do: "Oslo, capital of Norway", "city in Arizona". This learns those
/// names and marks a name-kind word as a place when its first meaning is one of them.
/// </summary>
public static partial class PlaceNameLearner
{
    private const string Name = @"(?<name>[A-Z][A-Za-z'’\-]+(?:\s+[A-Z][A-Za-z'’\-]+)*)";

    [GeneratedRegex(@"\bcapital of (?:the\s+)?" + Name)]
    private static partial Regex CapitalOf();

    [GeneratedRegex(@"\b(?:city|town|state|province|county|region|port|island|lake|river|mountain|capital|seaport|country|kingdom)s? in (?:the\s+)?(?:\w+ )?" + Name)]
    private static partial Regex PlaceIn();

    /// <summary>"Albany, New York": a name at the end of a place gloss, after a comma.</summary>
    [GeneratedRegex(@",\s+" + Name + @"\s*$")]
    private static partial Regex AfterComma();

    /// <summary>People, languages and beliefs are not places even when a place gloss names them.</summary>
    [GeneratedRegex(@"\b(person|people|language|ethnic|religion|dynasty|believer|tribe|surname)\b|(?:ism|ist)\b", RegexOptions.IgnoreCase)]
    private static partial Regex NotAPlace();

    /// <summary>蒙古人 (Mongol), 西文 (Spanish), 佛教 (Buddhism): words for people, languages and beliefs.</summary>
    private static bool PeopleOrLanguage(string simplified) =>
        simplified.Length > 1 && simplified[^1] is '人' or '语' or '文' or '话' or '教' or '族' or '字';

    public static List<CedictEntry> MarkPlaces(IReadOnlyList<CedictEntry> entries, out int marked)
    {
        var strong = new HashSet<string>(StringComparer.Ordinal);
        var afterComma = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var entry in entries.Where(e => e.Kind is WordKind.Place or WordKind.Name))
        foreach (var gloss in entry.Definitions)
        {
            if (entry.Kind == WordKind.Place)
            {
                foreach (Match m in CapitalOf().Matches(gloss)) strong.Add(m.Groups["name"].Value);
                foreach (Match m in PlaceIn().Matches(gloss)) strong.Add(m.Groups["name"].Value);
            }
            var comma = AfterComma().Match(gloss);
            if (comma.Success) afterComma[comma.Groups["name"].Value] = afterComma.GetValueOrDefault(comma.Groups["name"].Value) + 1;
        }
        foreach (var known in new[] { "USA", "US", "UK" }) strong.Add(known);
        // A name seen only after a comma counts once it is seen twice ("Albany, New York", "Ithaca, New York").
        foreach (var (name, seen) in afterComma)
            if (seen >= 2) strong.Add(name);

        var count = 0;
        var result = entries.Select(entry =>
        {
            if (entry.Kind != WordKind.Name || entry.Definitions.Count == 0)
                return entry;
            var first = entry.Definitions[0].Split(" (")[0].Trim(); // first meaning as CC-CEDICT lists it
            // "Norway" is a known place; so is "Chicago, USA" or "Los Angeles, California" (a name in a known place).
            var comma = AfterComma().Match(first);
            var known = strong.Contains(first) || (comma.Success && strong.Contains(comma.Groups["name"].Value));
            if (!known || NotAPlace().IsMatch(first) || entry.Definitions.Any(d => NotAPlace().IsMatch(d))
                || PeopleOrLanguage(entry.Simplified))
                return entry;
            count++;
            return PlaceNameFormatter.Format(KindClassifier.WithKind(entry, WordKind.Place));
        }).ToList();
        marked = count;
        return result;
    }
}
