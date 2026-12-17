namespace Example_Sentences;

public sealed class PathSettings
{
    /// <summary>Folder with the Tatoeba exports (see README).</summary>
    public string TatoebaFolder { get; set; } = string.Empty;

    /// <summary>The sorter's SQLite output: the word list for splitting sentences into words.</summary>
    public string Dictionary { get; set; } = string.Empty;

    public string Output { get; set; } = string.Empty;

    /// <summary>jieba's word list (dict.txt.big) for splitting sentences; empty or missing: the simple splitter.</summary>
    public string Jieba { get; set; } = string.Empty;

    /// <summary>Word counts (rime-essay) for dictionary words jieba doesn't know, like 好用.</summary>
    public string WordCounts { get; set; } = string.Empty;

    /// <summary>Where to write the next-word counts (word, next word, count) for the keyboard; empty: don't.</summary>
    public string WordPairs { get; set; } = string.Empty;
}

public sealed class SelectionSettings
{
    /// <summary>How many example sentences to keep per word.</summary>
    public int ExamplesPerWord { get; set; } = 3;

    /// <summary>Sentences with fewer Chinese characters are left out.</summary>
    public int MinChineseCharacters { get; set; } = 3;

    /// <summary>Longer sentences are left out (too long for a popup).</summary>
    public int MaxChineseCharacters { get; set; } = 25;

    /// <summary>Sentences containing any of these are left out (e.g. Tatoeba's ever-present 汤姆 and 玛丽).</summary>
    public List<string> ExcludedWords { get; set; } = new();

    /// <summary>Sentences whose English has any of these whole words are left out too (Tom, Mary).</summary>
    public List<string> ExcludedEnglishWords { get; set; } = new();

    /// <summary>
    /// Latin-letter words a sentence may contain (APP, SB, WC…). Any other Latin letters leave the
    /// sentence out, unless they are part of a dictionary word (AA制, K歌).
    /// </summary>
    public List<string> AllowedLatinWords { get; set; } = new();

    /// <summary>Sentences with these Tatoeba tags are left out (they need checking or fixing).</summary>
    public List<string> ExcludedTags { get; set; } = new();
}
