namespace ChineseTools;

/// <summary>
/// Word counts from a "word&lt;TAB&gt;count" list, like rime-essay's essay.txt (the sorter's usage
/// frequencies). Used to give words jieba doesn't know a realistic count.
/// </summary>
public sealed class WordCounts
{
    private readonly Dictionary<string, long> _counts = new(StringComparer.Ordinal);

    public long Total { get; private set; }

    public static WordCounts Load(string path)
    {
        var counts = new WordCounts();
        foreach (var line in File.ReadLines(path))
        {
            var tab = line.IndexOf('\t');
            if (tab <= 0 || !long.TryParse(line.AsSpan(tab + 1), out var count) || count <= 0) continue;
            var word = line[..tab];
            counts._counts[word] = counts._counts.GetValueOrDefault(word) + count;
            counts.Total += count;
        }
        return counts;
    }

    public long Count(string word) => _counts.GetValueOrDefault(word);
}
