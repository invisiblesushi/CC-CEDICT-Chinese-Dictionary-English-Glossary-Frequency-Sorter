using Chinese_Dictionary_English_glossary_frequency_sorter.Models;
using Chinese_Dictionary_English_glossary_frequency_sorter.Sorting.CharacterRules;

namespace Chinese_Dictionary_English_glossary_frequency_sorter.Sorting;

public static class DefinitionSorter
{
    public static IReadOnlyList<RankedGloss> Rank(IReadOnlyList<string> definitions) =>
        GlossScorer.RankAll(definitions);

    public static IReadOnlyList<string> Sort(IReadOnlyList<string> definitions) =>
        Rank(definitions).Select(ranked => ranked.Gloss).ToList();

    /// <summary>
    /// Places keep their order (English name first, then the description, as <c>PlaceNameFormatter</c> puts
    /// them); everything else is sorted by score.
    /// </summary>
    public static string JoinSorted(CedictEntry entry) =>
        JoinSorted(entry.Kind == WordKind.Place
            ? entry.Definitions
            : CommonGlosses.Order(entry, ProperNouns.SurnameOrder.Order(entry, CharacterGlossOrderRuleRegistry.Sort(entry))));

    public static string JoinSorted(IReadOnlyList<string> definitions) =>
        string.Join('|', definitions).Replace(';', '|');
}
