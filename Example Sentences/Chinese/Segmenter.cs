namespace Example_Sentences.Chinese;

/// <summary>
/// Splits a sentence into dictionary words, using as few pieces as possible (so 上海 stays one
/// word instead of 上 + 海). Anything not in the dictionary becomes single characters.
/// </summary>
public sealed class Segmenter(WordDictionary dictionary)
{
    public List<string> Split(string text)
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
