using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace AI_Glosses;

public sealed record Answer(Word Word, int Best, string Short);

/// <summary>
/// Checks the model's reply (spec 8.4): every answer must name a word that was asked, pick an existing meaning
/// number, and give a short meaning of at most 3 words (brackets allowed) with no Chinese and no dictionary notes.
/// </summary>
public static partial class AnswerChecker
{
    [GeneratedRegex(@"[\u3400-\u9FFF\uF900-\uFAFF]")]
    private static partial Regex Chinese();

    [GeneratedRegex(@"variant|\bsee\b|CL:|\bpr\.|surname|final particle|structural particle|designation", RegexOptions.IgnoreCase)]
    private static partial Regex DictionaryNote();

    /// <summary>Meanings that are only notes about the word, never what a learner means by it.</summary>
    [GeneratedRegex(@"^(also pr\.|Taiwan pr\.|pr\. \[|(old |unofficial |archaic )?variant of|CL:|see )", RegexOptions.IgnoreCase)]
    private static partial Regex NoteSense();

    public static (List<Answer> Good, List<(string Word, string Reason)> Bad) Check(IReadOnlyList<Word> asked, string reply)
    {
        var good = new List<Answer>();
        var bad = new List<(string, string)>();
        var answers = ReadAnswers(reply);
        if (answers is null)
        {
            bad.AddRange(asked.Select(w => (w.Simplified, "reply is not the expected JSON")));
            return (good, bad);
        }

        var byWord = asked.ToDictionary(w => w.Simplified);
        var answered = new HashSet<string>();
        foreach (var node in answers.OfType<JsonObject>())
        {
            string word;
            try { word = node["word"]?.ToString() ?? string.Empty; }
            catch (ArgumentException) { continue; } // repeated keys inside one answer
            if (!byWord.TryGetValue(word, out var asking) || !answered.Add(word)) continue;
            var reason = Problem(asking, node, out var best, out var shortMeaning);
            if (reason is null) good.Add(new Answer(asking, best, shortMeaning));
            else bad.Add((word, reason));
        }
        bad.AddRange(asked.Where(w => !answered.Contains(w.Simplified)).Select(w => (w.Simplified, "no answer for this word")));
        return (good, bad);
    }

    /// <summary>
    /// The "answers" array of a reply. Models sometimes repeat the key ({"answers":[...],"answers":[...]}), which
    /// JsonNode refuses; all of them are read. Null if the reply isn't JSON at all.
    /// </summary>
    private static JsonArray? ReadAnswers(string reply)
    {
        try
        {
            using var document = System.Text.Json.JsonDocument.Parse(reply);
            if (document.RootElement.ValueKind != System.Text.Json.JsonValueKind.Object) return null;
            var all = new JsonArray();
            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (property.Name != "answers" || property.Value.ValueKind != System.Text.Json.JsonValueKind.Array) continue;
                foreach (var item in property.Value.EnumerateArray())
                {
                    try { all.Add(JsonNode.Parse(item.GetRawText())); }
                    catch (Exception e) when (e is System.Text.Json.JsonException or ArgumentException) { }
                }
            }
            return all.Count > 0 ? all : null;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    /// <summary>Why a saved answer fails today's checks, or null if it passes (checks get stricter over time).</summary>
    public static string? Recheck(Word word, int best, string shortMeaning) =>
        Problem(word, new JsonObject { ["best"] = best, ["short"] = shortMeaning }, out _, out _);

    private static string? Problem(Word word, JsonObject node, out int best, out string shortMeaning)
    {
        best = 0;
        shortMeaning = (node["short"]?.ToString() ?? string.Empty).Trim().TrimEnd('.');
        if (!int.TryParse(node["best"]?.ToString(), out best)) return "best is not a number";
        var offered = Math.Min(word.Senses.Count, OllamaClient.MaxSenses);
        if (best < 1 || best > offered) return $"best {best} is not one of the {offered} meanings";
        if (NoteSense().IsMatch(word.Senses[best - 1]) && word.Senses.Any(x => !NoteSense().IsMatch(x)))
            return $"meaning {best} is only a note (\"{word.Senses[best - 1]}\")";
        if (shortMeaning.Length == 0) return "short meaning is empty";
        if (shortMeaning.IndexOfAny(['{', '}', '[', ']', '"', ':', '|']) >= 0) return "short meaning has stray symbols";
        if (Chinese().IsMatch(shortMeaning)) return "short meaning has Chinese";
        if (DictionaryNote().IsMatch(shortMeaning)) return "short meaning is a dictionary note";
        if (shortMeaning.Count(c => c == '(') != shortMeaning.Count(c => c == ')')) return "short meaning has unbalanced brackets";
        // "to", "a", "an" and "the" don't count: verbs must start with "to" ("to open a business" is 2 words).
        var words = Regex.Replace(shortMeaning, @"\([^)]*\)", "x")
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Count(w => w.ToLowerInvariant() is not ("to" or "a" or "an" or "the"));
        // Four-character words (mostly idioms, 改革开放) may use 4: their meaning rarely fits in 3.
        var maxWords = word.Simplified.EnumerateRunes().Count() == 4 ? 4 : 3;
        if (words > maxWords) return $"short meaning has {words} words";
        return null;
    }
}
