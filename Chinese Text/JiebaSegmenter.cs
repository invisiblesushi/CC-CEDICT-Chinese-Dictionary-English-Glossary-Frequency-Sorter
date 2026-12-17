namespace ChineseTools;

/// <summary>
/// Splits Chinese text into words the way jieba does (without its guessing of unknown words):
/// of all the ways to cut the text into known words, it takes the one whose words are most common
/// together. So 研究生命 becomes 研究 + 生命 ("study life"), not 研究生 + 命, which the
/// "fewest pieces" rule can't tell apart.
/// <para>
/// Word counts come from jieba's dict.txt.big (MIT, https://github.com/fxsjy/jieba): one word per
/// line, "word count tag". Runs of Latin letters and digits stay one piece (APP, 4S, 2026).
/// </para>
/// </summary>
public sealed class JiebaSegmenter
{
    // Words with their counts, plus every prefix of a word with count 0 (so the search knows when to stop).
    private readonly Dictionary<string, long> _counts = new(StringComparer.Ordinal);
    private double _logTotal;

    /// <summary>Number of words loaded (not counting prefixes).</summary>
    public int WordCount { get; private set; }

    /// <summary>
    /// Loads jieba's word list. [extraWords]: words to know even if jieba doesn't (e.g. CC-CEDICT
    /// headwords, like 好用). Their count comes from [extraCounts] (e.g. rime-essay), scaled to
    /// jieba's totals, or else a small count so they still beat unknown single characters.
    /// </summary>
    public static JiebaSegmenter Load(string dictionaryPath, IEnumerable<string>? extraWords = null, WordCounts? extraCounts = null)
    {
        var segmenter = new JiebaSegmenter();
        long total = 0;
        foreach (var line in File.ReadLines(dictionaryPath))
        {
            var parts = line.Split(' ');
            if (parts.Length < 2 || !long.TryParse(parts[1], out var count)) continue;
            total += segmenter.Add(parts[0], count);
        }
        var scale = extraCounts is { Total: > 0 } ? (double)total / extraCounts.Total : 0;
        long added = 0;
        foreach (var word in extraWords ?? [])
        {
            if (segmenter._counts.GetValueOrDefault(word) != 0) continue;
            var count = Math.Max(ExtraWordCount, (long)((extraCounts?.Count(word) ?? 0) * scale));
            added += segmenter.Add(word, count);
        }
        total += added;
        segmenter._logTotal = Math.Log(total);
        return segmenter;
    }

    private long Add(string word, long count)
    {
        if (word.Length == 0 || count <= 0) return 0;
        var isNew = _counts.GetValueOrDefault(word) == 0;
        _counts[word] = count;
        if (isNew) WordCount++;
        for (var i = 1; i < word.Length; i++) _counts.TryAdd(word[..i], 0);
        return count;
    }

    /// <summary>True if [word] is in the word list (not just a prefix of one).</summary>
    public bool IsWord(string word) => _counts.GetValueOrDefault(word) > 0;

    public List<string> Split(string text)
    {
        var pieces = new List<string>();
        var start = 0;
        // Han runs go through the word search; everything else is split by kind.
        while (start < text.Length)
        {
            var end = start + 1;
            var kind = KindOf(text[start]);
            while (end < text.Length && KindOf(text[end]) == kind && kind != Kind.Other) end++;
            var run = text[start..end];
            if (kind == Kind.Han) pieces.AddRange(SplitHan(run));
            else pieces.Add(run);
            start = end;
        }
        return pieces;
    }

    private List<string> SplitHan(string text)
    {
        var n = text.Length;
        // best[i]: the best score for text[i..]; next[i]: where the first word of that ends.
        var best = new double[n + 1];
        var next = new int[n + 1];
        for (var i = n - 1; i >= 0; i--)
        {
            best[i] = double.NegativeInfinity;
            for (var j = i + 1; j <= n; j++)
            {
                var word = text[i..j];
                if (!_counts.TryGetValue(word, out var count)) break; // no longer word starts here
                if (count == 0 && j > i + 1) continue;                // only a prefix
                var score = Math.Log(Math.Max(count, 1)) - _logTotal + best[j];
                if (score > best[i])
                {
                    best[i] = score;
                    next[i] = j;
                }
            }
            if (double.IsNegativeInfinity(best[i]))
            {
                // A character jieba has never seen: on its own.
                var size = char.IsHighSurrogate(text[i]) && i + 1 < n ? 2 : 1; // keep a surrogate pair whole
                best[i] = -_logTotal + best[i + size];
                next[i] = i + size;
            }
        }
        var pieces = new List<string>();
        for (var i = 0; i < n; i = next[i]) pieces.Add(text[i..next[i]]);
        return pieces;
    }

    private enum Kind { Han, Latin, Space, Other }

    private static Kind KindOf(char c)
    {
        if (Han.IsHan(c)) return Kind.Han;
        if (c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or >= 'Ａ' and <= 'ｚ' or >= '０' and <= '９') return Kind.Latin;
        if (char.IsWhiteSpace(c)) return Kind.Space;
        return Kind.Other;
    }

    /// <summary>Count given to words only the extra list knows; jieba's rarest words have about 3.</summary>
    private const long ExtraWordCount = 3;
}
