using Example_Sentences.Chinese;
using Example_Sentences.Tatoeba;

namespace Example_Sentences;

/// <summary>
/// Counts which word follows which in Tatoeba's Chinese sentences (我们 → 一起), for the
/// keyboard's next-word suggestions. Uses every Chinese sentence, with or without English, except
/// those tagged as needing a fix or containing the stock names (汤姆, 玛丽). Sentences are split
/// with the same splitter as the examples, in Simplified; only neighbouring Chinese words count
/// (punctuation, numbers and Latin letters break the chain).
/// </summary>
public static class WordPairCounter
{
    public static Dictionary<(string Word, string Next), int> Count(
        IEnumerable<TatoebaSentence> sentences, ISet<long> badlyTagged, Segmenter segmenter,
        OpenCcConverter converter, SelectionSettings settings)
    {
        var pairs = new Dictionary<(string, string), int>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var sentence in sentences)
        {
            var text = sentence.Text;
            if (badlyTagged.Contains(sentence.Id) || settings.ExcludedWords.Any(text.Contains)) continue;
            var simplified = converter.LooksTraditional(text) ? converter.ToSimplified(text) : text;
            if (!seen.Add(simplified)) continue; // the same sentence again (both scripts)
            string? previous = null;
            foreach (var piece in segmenter.Split(simplified))
            {
                if (!piece.All(ChineseText.IsHan))
                {
                    previous = null;
                    continue;
                }
                if (previous is not null) pairs[(previous, piece)] = pairs.GetValueOrDefault((previous, piece)) + 1;
                previous = piece;
            }
        }
        return pairs;
    }

    /// <summary>Writes "word&lt;TAB&gt;next&lt;TAB&gt;count", most common first, leaving out pairs seen fewer than [minCount] times.</summary>
    public static int Write(string path, Dictionary<(string Word, string Next), int> pairs, int minCount)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var writer = new StreamWriter(path, false, new System.Text.UTF8Encoding(false));
        writer.WriteLine("# Next-word counts from Tatoeba Chinese sentences (CC BY 2.0 FR, https://tatoeba.org). Simplified.");
        var written = 0;
        foreach (var ((word, next), count) in pairs.Where(p => p.Value >= minCount).OrderByDescending(p => p.Value).ThenBy(p => p.Key.Word, StringComparer.Ordinal))
        {
            writer.WriteLine($"{word}\t{next}\t{count}");
            written++;
        }
        return written;
    }
}
