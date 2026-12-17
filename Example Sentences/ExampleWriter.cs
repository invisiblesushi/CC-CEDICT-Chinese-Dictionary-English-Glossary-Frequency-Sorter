using Microsoft.Data.Sqlite;

namespace Example_Sentences;

public static class ExampleWriter
{
    public static (int Sentences, int Words) Write(
        string databasePath, Dictionary<string, List<Example>> perWord, Func<string, IEnumerable<string?>> traditionalOf,
        IReadOnlyDictionary<string, string> info)
    {
        var directory = Path.GetDirectoryName(databasePath);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        if (File.Exists(databasePath)) File.Delete(databasePath);

        using var connection = new SqliteConnection($"Data Source={databasePath};Pooling=False");
        connection.Open();
        using (var schema = connection.CreateCommand())
        {
            schema.CommandText = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Database", "Schema.sql"));
            schema.ExecuteNonQuery();
        }

        using var transaction = connection.BeginTransaction();
        var insertSentence = connection.CreateCommand();
        insertSentence.CommandText = """
            INSERT OR IGNORE INTO sentences (id, simplified, traditional, english, chinese_author, english_id, english_author)
            VALUES ($id, $simplified, $traditional, $english, $chineseAuthor, $englishId, $englishAuthor);
            """;
        foreach (var name in new[] { "$id", "$simplified", "$traditional", "$english", "$chineseAuthor", "$englishId", "$englishAuthor" })
            insertSentence.Parameters.Add(new SqliteParameter { ParameterName = name });
        var insertLink = connection.CreateCommand();
        insertLink.CommandText = "INSERT OR IGNORE INTO word_examples (word, rank, sentence) VALUES ($word, $rank, $sentence);";
        foreach (var name in new[] { "$word", "$rank", "$sentence" })
            insertLink.Parameters.Add(new SqliteParameter { ParameterName = name });

        var sentences = new HashSet<long>();
        foreach (var (word, examples) in perWord.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            for (var rank = 0; rank < examples.Count; rank++)
            {
                var example = examples[rank];
                if (sentences.Add(example.Chinese.Id))
                {
                    insertSentence.Parameters["$id"].Value = example.Chinese.Id;
                    insertSentence.Parameters["$simplified"].Value = example.Simplified;
                    insertSentence.Parameters["$traditional"].Value = example.Traditional;
                    insertSentence.Parameters["$english"].Value = example.English.Text;
                    insertSentence.Parameters["$chineseAuthor"].Value = example.Chinese.Author;
                    insertSentence.Parameters["$englishId"].Value = example.English.Id;
                    insertSentence.Parameters["$englishAuthor"].Value = example.English.Author;
                    insertSentence.ExecuteNonQuery();
                }
                foreach (var form in traditionalOf(word).Prepend(word).OfType<string>().Distinct())
                {
                    insertLink.Parameters["$word"].Value = form;
                    insertLink.Parameters["$rank"].Value = rank;
                    insertLink.Parameters["$sentence"].Value = example.Chinese.Id;
                    insertLink.ExecuteNonQuery();
                }
            }
        }

        var insertInfo = connection.CreateCommand();
        insertInfo.CommandText = "INSERT INTO info (key, value) VALUES ($key, $value);";
        insertInfo.Parameters.Add(new SqliteParameter { ParameterName = "$key" });
        insertInfo.Parameters.Add(new SqliteParameter { ParameterName = "$value" });
        foreach (var (key, value) in info)
        {
            insertInfo.Parameters["$key"].Value = key;
            insertInfo.Parameters["$value"].Value = value;
            insertInfo.ExecuteNonQuery();
        }
        transaction.Commit();

        using (var vacuum = connection.CreateCommand())
        {
            vacuum.CommandText = "VACUUM;";
            vacuum.ExecuteNonQuery();
        }
        return (sentences.Count, perWord.Count);
    }
}
