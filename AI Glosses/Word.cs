using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;

namespace AI_Glosses;

/// <summary>A word to ask about, with its CC-CEDICT meanings numbered from 1.</summary>
public sealed record Word(string Simplified, string Traditional, string Pinyin, IReadOnlyList<string> Senses)
{
    /// <summary>Changes when CC-CEDICT's meanings change, so the cached answer is asked again.</summary>
    public string SensesHash => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n", Senses))))[..16];
}

public static class WordSource
{
    /// <summary>
    /// The [limit] most common words (by rime-essay weight of their Traditional form) that are common words, not
    /// surnames, places or names, and have at least two meanings to choose from.
    /// </summary>
    public static List<Word> MostCommon(string dictionaryPath, string frequencyPath, int limit)
    {
        var weight = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var line in File.ReadLines(frequencyPath, Encoding.UTF8))
        {
            var tab = line.IndexOf('\t');
            if (tab > 0 && long.TryParse(line.AsSpan(tab + 1).Trim(), out var w))
                weight[line[..tab]] = Math.Max(weight.GetValueOrDefault(line[..tab]), w);
        }

        using var connection = new SqliteConnection($"Data Source={dictionaryPath};Mode=ReadOnly;Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT simplified, traditional, pinyin, definitionsInEnglish FROM entries WHERE simplified <> '' AND kind = 'common'";
        var words = new List<(Word Word, long Weight)>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var senses = Senses(reader.GetString(3));
            if (senses.Count < 2) continue; // nothing to choose
            var traditional = reader.GetString(1);
            words.Add((new Word(reader.GetString(0), traditional, reader.GetString(2), senses), weight.GetValueOrDefault(traditional)));
        }
        return words.Where(w => w.Weight > 0).OrderByDescending(w => w.Weight).Take(limit).Select(w => w.Word).ToList();
    }

    /// <summary>
    /// The sorter joins meanings with '|' and turns CC-CEDICT's ';' into '|' too, keeping the space after it:
    /// "to live| to reside|to stop" is two meanings, "to live; to reside" and "to stop".
    /// </summary>
    public static List<string> Senses(string definitions)
    {
        var senses = new List<string>();
        foreach (var part in definitions.Split('|'))
        {
            if (part.Length == 0) continue;
            if (part.StartsWith(' ') && senses.Count > 0) senses[^1] += ";" + part;
            else senses.Add(part.Trim());
        }
        return senses;
    }
}
