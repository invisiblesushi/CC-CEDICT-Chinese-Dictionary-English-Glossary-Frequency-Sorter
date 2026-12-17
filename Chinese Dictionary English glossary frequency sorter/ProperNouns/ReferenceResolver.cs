using System.Text.RegularExpressions;
using Chinese_Dictionary_English_glossary_frequency_sorter.Models;

namespace Chinese_Dictionary_English_glossary_frequency_sorter.ProperNouns;

/// <summary>
/// Replaces "see X" glosses with X's own meanings (spec 6.3, bug B4). 深圳 is only "see 深圳市[Shen1 zhen4
/// Shi4]" in CC-CEDICT; after this it reads "Shenzhen" + "sub-provincial city in Guangdong Province".
/// One hop only. With several targets (西安 → 西安市, 西安区) the bigger place comes first (省/市 before
/// 区/县/…). References that can't be found stay, cleaned ("see 深圳市").
/// </summary>
public static partial class ReferenceResolver
{
    [GeneratedRegex(@"^see (?:(?<trad>[^\s\[\]|]+)\|)?(?<simp>[^\s\[\]|]+)\[(?<pinyin>[^\]]+)\]$")]
    private static partial Regex SeeReference();

    private const int MaxGlossesFromFirstTarget = 3;
    private const int MaxGlossesFromOtherTargets = 2;

    public static bool IsReference(string gloss) => SeeReference().IsMatch(gloss);

    public static List<CedictEntry> Resolve(IReadOnlyList<CedictEntry> entries, out int resolvedCount)
    {
        var byTraditional = entries.ToLookup(e => e.Traditional);
        var bySimplified = entries.ToLookup(e => e.Simplified);
        var count = 0;

        var result = entries.Select(entry =>
        {
            if (!entry.Definitions.Any(IsReference))
                return entry;

            var resolved = new List<(int Order, int Level, CedictEntry Target)>();
            var others = new List<string>();
            var order = 0;
            foreach (var gloss in entry.Definitions)
            {
                var match = SeeReference().Match(gloss);
                var target = match.Success ? FindTarget(match, byTraditional, bySimplified, entry) : null;
                if (target is null)
                    others.Add(GlossCleaner.CleanReferences(gloss));
                else
                    resolved.Add((order++, AdministrativeLevel(target.Simplified), target));
            }
            if (resolved.Count == 0)
                return KindClassifier.WithKind(entry, entry.Kind, others);

            count++;
            var glosses = new List<string>();
            var first = true;
            foreach (var (_, _, target) in resolved.OrderBy(r => r.Level).ThenBy(r => r.Order))
            {
                var take = first ? MaxGlossesFromFirstTarget : MaxGlossesFromOtherTargets;
                glosses.AddRange(target.Definitions.Where(d => !IsReference(d)).Take(take));
                first = false;
            }
            glosses.AddRange(others);
            glosses = glosses.Distinct(StringComparer.OrdinalIgnoreCase).ToList();

            // A name that points to a place is that place (深圳 → 深圳市).
            var kind = KindClassifier.IsProperNoun(entry) && resolved.Any(r => r.Target.Kind == WordKind.Place)
                ? WordKind.Place
                : entry.Kind;
            return KindClassifier.WithKind(entry, kind, glosses);
        }).ToList();

        resolvedCount = count;
        return result;
    }

    private static CedictEntry? FindTarget(
        Match match, ILookup<string, CedictEntry> byTraditional, ILookup<string, CedictEntry> bySimplified, CedictEntry source)
    {
        var simplified = match.Groups["simp"].Value;
        var traditional = match.Groups["trad"].Success ? match.Groups["trad"].Value : null;
        var candidates = (traditional is not null
                ? byTraditional[traditional].Where(e => e.Simplified == simplified)
                : bySimplified[simplified].Concat(byTraditional[simplified]))
            .Where(e => !ReferenceEquals(e, source) && e.Definitions.Any(d => !IsReference(d)))
            .Distinct()
            .ToList();
        var pinyin = Normalize(match.Groups["pinyin"].Value);
        return candidates.FirstOrDefault(e => e.PinyinNumbered.Split('|').Any(r => Normalize(r) == pinyin))
               ?? (candidates.Count == 1 ? candidates[0] : null);
    }

    /// <summary>Provinces and cities before districts, counties, towns.</summary>
    private static int AdministrativeLevel(string place) => place.Length > 0 && place[^1] is '省' or '市' ? 0 : 1;

    private static string Normalize(string pinyin) =>
        Regex.Replace(pinyin.ToLowerInvariant().Replace("u:", "v"), @"\s+", " ").Trim();
}
