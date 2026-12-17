using Chinese_Dictionary_English_glossary_frequency_sorter.Models;
using Chinese_Dictionary_English_glossary_frequency_sorter.Sorting.Data;

namespace Chinese_Dictionary_English_glossary_frequency_sorter.ProperNouns;

/// <summary>
/// Puts "surname X" where people expect it (spec 6.1, bug B3). The scorer sinks every "surname" gloss,
/// so 陈 showed "old" first; now 陈 starts with "surname Chen", and everyday words that are also surnames
/// keep their everyday meaning first with the surname second (黄 → "yellow", "surname Huang").
/// </summary>
public static class SurnameOrder
{
    public static bool IsSurname(CedictEntry entry) =>
        Surnames.Common.Contains(entry.Simplified) && entry.Definitions.Any(IsSurnameGloss);

    /// <summary>[sorted] glosses of [entry] with the surname gloss moved to its place.</summary>
    public static IReadOnlyList<string> Order(CedictEntry entry, IReadOnlyList<string> sorted)
    {
        if (!IsSurname(entry))
            return sorted;
        var surname = sorted.First(IsSurnameGloss);
        var rest = sorted.Where(g => !ReferenceEquals(g, surname)).ToList();
        var position = Surnames.EverydayFirst.Contains(entry.Simplified) ? Math.Min(1, rest.Count) : 0;
        rest.Insert(position, surname);
        return rest;
    }

    /// <summary>Kind for a listed surname: "surname" when the surname comes first, else the kind it already has.</summary>
    public static string KindFor(CedictEntry entry) =>
        IsSurname(entry) && !Surnames.EverydayFirst.Contains(entry.Simplified) ? WordKind.Surname : entry.Kind;

    private static bool IsSurnameGloss(string gloss) => gloss.StartsWith("surname ", StringComparison.OrdinalIgnoreCase);
}
