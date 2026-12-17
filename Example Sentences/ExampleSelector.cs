using ChineseTools;
using Example_Sentences.Chinese;
using Example_Sentences.Tatoeba;

namespace Example_Sentences;

/// <summary>A Chinese sentence with its English translation, ready to write.</summary>
public sealed record Example(
    TatoebaSentence Chinese, string Simplified, string Traditional, TatoebaSentence English,
    IReadOnlyList<string> Words, double Score);

/// <summary>
/// Turns Tatoeba sentence pairs into example sentences per dictionary word: filters out what
/// learners shouldn't see, writes each sentence in both scripts, and ranks them so the easiest,
/// most natural sentences come first.
/// </summary>
public sealed class ExampleSelector(
    WordDictionary dictionary, OpenCcConverter converter, SelectionSettings settings, JiebaSegmenter? jieba = null)
{
    private readonly Segmenter _segmenter = new(dictionary, jieba);
    private readonly HashSet<string> _allowedLatin = new(settings.AllowedLatinWords, StringComparer.Ordinal);

    public Dictionary<string, int> Rejected { get; } = new();

    /// <summary>Keeps the sentence pairs worth showing. [english] holds the linked English sentences.</summary>
    public List<Example> Filter(
        IEnumerable<TatoebaSentence> chinese, IReadOnlyDictionary<long, List<long>> links,
        IReadOnlyDictionary<long, TatoebaSentence> english, ISet<long> badlyTagged,
        ISet<string> nativeChinese, ISet<string> nativeEnglish)
    {
        var kept = new List<Example>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var sentence in chinese.OrderBy(s => s.Id))
        {
            var text = sentence.Text.Trim();
            string? reason = null;
            var translation = BestTranslation(sentence.Id, links, english, nativeEnglish);
            var han = ChineseText.CountHan(text);
            List<string>? pieces = null;
            if (badlyTagged.Contains(sentence.Id)) reason = "tagged as needing a check";
            else if (translation is null) reason = "no English translation";
            else if (han < settings.MinChineseCharacters) reason = $"under {settings.MinChineseCharacters} Chinese characters";
            else if (han > settings.MaxChineseCharacters) reason = $"over {settings.MaxChineseCharacters} Chinese characters";
            else if (settings.ExcludedWords.Any(text.Contains)) reason = "excluded name (汤姆, 玛丽…)";
            else if (settings.ExcludedEnglishWords.Any(w => ContainsWord(translation.Text, w))) reason = "excluded name in the English (Tom, Mary…)";
            string simplified = text, traditional = text;
            if (reason is null)
            {
                // Both scripts: from the author's text; Traditional in Taiwan's standard forms.
                if (converter.LooksTraditional(text))
                {
                    traditional = converter.TaiwanForms(text);
                    simplified = converter.ToSimplified(text);
                }
                else
                {
                    traditional = converter.ToTaiwan(text);
                }
                pieces = _segmenter.Split(simplified);
                if (!LatinLettersAllowed(simplified, pieces)) reason = "Latin letters";
            }
            if (reason is not null)
            {
                Rejected[reason] = Rejected.GetValueOrDefault(reason) + 1;
                continue;
            }

            var words = pieces!.Where(p => dictionary.IsWord(p) && ChineseText.HasHan(p)).ToList();
            // The same sentence written twice (in both scripts, or with other punctuation): keep the first.
            var key = new string(simplified.Where(c => ChineseText.IsHan(c) || char.IsLetterOrDigit(c)).ToArray());
            if (!seen.Add(key))
            {
                Rejected["same sentence again"] = Rejected.GetValueOrDefault("same sentence again") + 1;
                continue;
            }
            var bonus = nativeChinese.Contains(sentence.Author) ? NativeAuthorBonus : 0;
            kept.Add(new Example(sentence, simplified, traditional, translation!, words, bonus));
        }
        return kept;
    }

    /// <summary>
    /// Scores every example, then picks the best few per word. Easy sentences win: about 10
    /// characters long, made of common words (counted over all kept sentences), by a native speaker.
    /// </summary>
    public Dictionary<string, List<Example>> PickPerWord(List<Example> examples)
    {
        var frequency = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var example in examples)
            foreach (var word in example.Words.Distinct())
                frequency[word] = frequency.GetValueOrDefault(word) + 1;
        double total = examples.Count;

        var scored = examples.Select(example =>
        {
            var length = ChineseText.CountHan(example.Simplified);
            var hardness = example.Words.Sum(w => -Math.Log((frequency.GetValueOrDefault(w) + 1) / total));
            var score = example.Score - LengthWeight * Math.Abs(length - IdealLength) - HardnessWeight * hardness;
            return example with { Score = score };
        }).OrderByDescending(e => e.Score).ThenBy(e => e.Chinese.Id).ToList();

        var perWord = new Dictionary<string, List<Example>>(StringComparer.Ordinal);
        foreach (var example in scored)
        {
            foreach (var word in example.Words.Distinct())
            {
                if (!perWord.TryGetValue(word, out var list)) perWord[word] = list = new List<Example>();
                if (list.Count < settings.ExamplesPerWord) list.Add(example);
            }
        }
        return perWord;
    }

    /// <summary>Latin letters only as part of a dictionary word (AA制, K歌) or an allowed word (APP, SB, WC).</summary>
    private bool LatinLettersAllowed(string text, List<string> pieces)
    {
        if (!text.Any(ChineseText.IsLatinLetter)) return true;
        // Positions covered by dictionary words that mix Latin letters with Chinese (AA制).
        var covered = new bool[text.Length];
        var position = 0;
        foreach (var piece in pieces)
        {
            if (piece.Length > 1 && dictionary.IsWord(piece) && ChineseText.HasHan(piece))
                for (var i = 0; i < piece.Length; i++) covered[position + i] = true;
            position += piece.Length;
        }
        for (var i = 0; i < text.Length;)
        {
            if (!ChineseText.IsLatinLetter(text[i])) { i++; continue; }
            var start = i;
            while (i < text.Length && ChineseText.IsLatinLetter(text[i])) i++;
            var run = text[start..i];
            var inWord = Enumerable.Range(start, i - start).All(p => covered[p]);
            if (!inWord && !_allowedLatin.Contains(run)) return false;
        }
        return true;
    }

    /// <summary>[word] as a whole word in English text ("Tom" but not "Tomorrow").</summary>
    private static bool ContainsWord(string text, string word) =>
        System.Text.RegularExpressions.Regex.IsMatch(text, $@"\b{System.Text.RegularExpressions.Regex.Escape(word)}\b");

    /// <summary>The English translation to show: by a native English speaker if possible, then one with a named author, then the shortest.</summary>
    private static TatoebaSentence? BestTranslation(
        long id, IReadOnlyDictionary<long, List<long>> links, IReadOnlyDictionary<long, TatoebaSentence> english,
        ISet<string> nativeEnglish)
    {
        if (!links.TryGetValue(id, out var linked)) return null;
        return linked.Select(e => english.GetValueOrDefault(e)).OfType<TatoebaSentence>()
            .OrderByDescending(e => nativeEnglish.Contains(e.Author))
            .ThenByDescending(e => e.Author.Length > 0) // a named author can be credited
            .ThenBy(e => e.Text.Length)
            .ThenBy(e => e.Id)
            .FirstOrDefault();
    }

    private const double NativeAuthorBonus = 0.7;
    private const double IdealLength = 10;
    private const double LengthWeight = 0.15;
    private const double HardnessWeight = 0.08;
}
