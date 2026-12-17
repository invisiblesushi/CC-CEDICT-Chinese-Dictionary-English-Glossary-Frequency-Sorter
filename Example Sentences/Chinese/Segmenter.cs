using ChineseTools;

namespace Example_Sentences.Chinese;

/// <summary>
/// Splits a sentence into dictionary words. With [jieba]: jieba's split (most common words
/// together, so 研究生命 is 研究 + 生命); any piece jieba knows but the dictionary doesn't
/// (一个人) is split again into dictionary words, so every word still gets its examples.
/// Without jieba: as few dictionary pieces as possible.
/// </summary>
public sealed class Segmenter(WordDictionary dictionary, JiebaSegmenter? jieba = null)
{
    public List<string> Split(string text)
    {
        if (jieba is null) return SplitFewest(text);
        // Proverbs written with a comma (种瓜得瓜，种豆得豆) stay whole; jieba would cut at the comma.
        foreach (var proverb in _commaWords.Value)
        {
            var at = text.IndexOf(proverb, StringComparison.Ordinal);
            if (at < 0) continue;
            var parts = new List<string>();
            if (at > 0) parts.AddRange(Split(text[..at]));
            parts.Add(proverb);
            if (at + proverb.Length < text.Length) parts.AddRange(Split(text[(at + proverb.Length)..]));
            return parts;
        }
        var pieces = new List<string>();
        foreach (var piece in jieba.Split(text))
        {
            if (piece.Length > 1 && ChineseText.HasHan(piece) && !dictionary.IsWord(piece)) pieces.AddRange(SplitFewest(piece));
            else pieces.Add(piece);
        }
        return MergeIntoWords(pieces);
    }

    /// <summary>
    /// jieba cuts finer than CC-CEDICT (美国 + 人, 孩子 + 们): neighbouring pieces that together
    /// are a dictionary word become that word again, longest first. Only whole pieces are joined,
    /// so jieba's boundaries (和 | 尚未) are never cut through.
    /// </summary>
    private List<string> MergeIntoWords(List<string> pieces)
    {
        var merged = new List<string>();
        var i = 0;
        while (i < pieces.Count)
        {
            var take = 1;
            for (var count = Math.Min(MaxMergedPieces, pieces.Count - i); count > 1; count--)
            {
                var joined = string.Concat(pieces.Skip(i).Take(count));
                if (joined.Length <= dictionary.LongestWord && dictionary.IsWord(joined)) { take = count; break; }
            }
            merged.Add(take == 1 ? pieces[i] : string.Concat(pieces.Skip(i).Take(take)));
            i += take;
        }
        return merged;
    }

    private const int MaxMergedPieces = 4;

    // Dictionary words with a comma in them, longest first.
    private readonly Lazy<List<string>> _commaWords = new(() =>
        dictionary.Words.Where(w => w.Contains('，')).OrderByDescending(w => w.Length).ToList());

    /// <summary>As few dictionary pieces as possible (上海 stays one word); unknown characters on their own.</summary>
    public List<string> SplitFewest(string text)
    {
        var n = text.Length;
        var cost = new int[n + 1];
        var length = new int[n + 1];
        Array.Fill(cost, int.MaxValue);
        cost[0] = 0;
        for (var end = 1; end <= n; end++)
        {
            for (var size = 1; size <= Math.Min(dictionary.LongestWord, end); size++)
            {
                var start = end - size;
                if (cost[start] == int.MaxValue) continue;
                var piece = text.Substring(start, size);
                var known = dictionary.IsWord(piece);
                if (size > 1 && !known) continue;
                // An unknown Chinese character costs more, so known words win.
                var step = known || !ChineseText.IsHan(piece[0]) ? 1 : 2;
                if (cost[start] + step < cost[end])
                {
                    cost[end] = cost[start] + step;
                    length[end] = size;
                }
            }
        }
        var pieces = new List<string>();
        for (var end = n; end > 0; end -= length[end]) pieces.Add(text.Substring(end - length[end], length[end]));
        pieces.Reverse();
        return pieces;
    }
}
