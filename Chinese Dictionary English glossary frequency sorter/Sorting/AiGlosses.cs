using Microsoft.Data.Sqlite;

namespace Chinese_Dictionary_English_glossary_frequency_sorter.Sorting;

/// <summary>
/// The local AI's answers from the "AI Glosses" project (data/ai/ai_glosses.sqlite): for common words, which
/// CC-CEDICT meaning to list first and a short form for under a keyboard candidate. Used for words that are not
/// in the hand-picked list (common-glosses.tsv wins). Optional: without the file nothing changes.
/// </summary>
public static class AiGlosses
{
    public static Dictionary<string, (string BestSense, string Short)> Load(string? path)
    {
        var answers = new Dictionary<string, (string, string)>(StringComparer.Ordinal);
        if (path is null || !File.Exists(path))
            return answers;
        using var connection = new SqliteConnection($"Data Source={path};Mode=ReadOnly;Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT word, best_sense, short FROM ai_glosses";
        using var reader = command.ExecuteReader();
        while (reader.Read())
            answers[reader.GetString(0)] = (reader.GetString(1), reader.GetString(2));
        return answers;
    }
}
