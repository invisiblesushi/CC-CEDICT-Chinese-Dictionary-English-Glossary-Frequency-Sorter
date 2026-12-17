using System.Text.RegularExpressions;
using Chinese_Dictionary_English_glossary_frequency_sorter.Models;

namespace Chinese_Dictionary_English_glossary_frequency_sorter.ProperNouns;

/// <summary>
/// Puts a place's English name first, on its own (spec 6.2): "Beijing municipality, capital of the People's
/// Republic of China (short name 京[Jing1])" becomes "Beijing" + "municipality, capital of the People's Republic
/// of China". The keyboard shows the first gloss under a candidate, so 北京 shows "Beijing".
/// </summary>
public static partial class PlaceNameFormatter
{
    [GeneratedRegex(@"^(?<name>[A-Z][\p{L}'’\- .]+?)(?=,| \(| municipality| city| province| county| district| prefecture| special| autonomous)")]
    private static partial Regex NameThenDescription();

    public static CedictEntry Format(CedictEntry entry)
    {
        if (entry.Kind != WordKind.Place || entry.Definitions.Count == 0)
            return entry;

        // "see …" glosses are left for ReferenceResolver; the first real gloss is the one to split.
        string Clean(string gloss) => ReferenceResolver.IsReference(gloss) ? gloss : GlossCleaner.CleanPlaceDescription(gloss);
        var firstIndex = entry.Definitions.ToList().FindIndex(d => !ReferenceResolver.IsReference(d));
        var match = firstIndex < 0 ? Match.Empty : NameThenDescription().Match(entry.Definitions[firstIndex]);
        if (!match.Success)
            return KindClassifier.WithKind(entry, entry.Kind, entry.Definitions.Select(Clean).ToList());

        var first = entry.Definitions[firstIndex];
        var name = match.Groups["name"].Value.Trim();
        var description = GlossCleaner.CleanPlaceDescription(first[match.Length..].TrimStart(',', ' '));
        var glosses = entry.Definitions.Take(firstIndex).Select(Clean).ToList();
        glosses.Add(name);
        if (description.Length > 0)
            glosses.Add(description);
        glosses.AddRange(entry.Definitions.Skip(firstIndex + 1).Select(Clean));
        return KindClassifier.WithKind(entry, entry.Kind, glosses.Where(g => g.Length > 0).Distinct().ToList());
    }
}
