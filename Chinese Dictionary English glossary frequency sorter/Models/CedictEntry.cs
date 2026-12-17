namespace Chinese_Dictionary_English_glossary_frequency_sorter.Models;

public sealed class CedictEntry
{
    public required string Simplified { get; init; }
    public required string Traditional { get; init; }
    public required string Pinyin { get; init; }

    /// <summary>Pinyin as CC-CEDICT writes it (Shen1 zhen4), readings joined with '|'. Used to follow "see" references.</summary>
    public string PinyinNumbered { get; init; } = string.Empty;

    public required IReadOnlyList<string> Definitions { get; init; }

    /// <summary>What kind of word this is (see <see cref="WordKind"/>).</summary>
    public string Kind { get; init; } = WordKind.Common;
}

/// <summary>Values of the <c>kind</c> column.</summary>
public static class WordKind
{
    public const string Common = "common";
    public const string Surname = "surname";
    public const string Place = "place";
    public const string Name = "name";
}
