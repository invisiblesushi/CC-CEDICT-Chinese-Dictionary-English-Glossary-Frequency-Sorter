using Microsoft.Data.Sqlite;

namespace AI_Glosses;

/// <summary>
/// The answers, kept between runs in data/ai/ai_glosses.sqlite (spec 8.1). A word is asked again only when its
/// CC-CEDICT meanings change. The sorter reads this file when it builds the dictionary.
/// </summary>
public sealed class AnswerCache : IDisposable
{
    private readonly SqliteConnection _connection;

    public AnswerCache(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        _connection = new SqliteConnection($"Data Source={path};Pooling=False");
        _connection.Open();
        Execute("""
            CREATE TABLE IF NOT EXISTS ai_glosses (
                word TEXT PRIMARY KEY,          -- simplified
                senses_hash TEXT NOT NULL,      -- the CC-CEDICT meanings this answer was given for
                best INTEGER NOT NULL,          -- number of the chosen meaning (from 1)
                best_sense TEXT NOT NULL,       -- that meaning's text
                short TEXT NOT NULL,            -- 1-3 words for under a candidate
                model TEXT NOT NULL,
                created TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS ai_failures (
                word TEXT NOT NULL,
                reason TEXT NOT NULL,
                model TEXT NOT NULL,
                created TEXT NOT NULL
            );
            """);
    }

    /// <summary>Forgets a saved answer (it is asked again).</summary>
    public void Forget(string simplified)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "DELETE FROM ai_glosses WHERE word = $word";
        command.Parameters.AddWithValue("$word", simplified);
        command.ExecuteNonQuery();
    }

    public bool Has(Word word)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "SELECT 1 FROM ai_glosses WHERE word = $word AND senses_hash = $hash";
        command.Parameters.AddWithValue("$word", word.Simplified);
        command.Parameters.AddWithValue("$hash", word.SensesHash);
        return command.ExecuteScalar() is not null;
    }

    public (int Best, string BestSense, string Short)? Get(string simplified)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "SELECT best, best_sense, short FROM ai_glosses WHERE word = $word";
        command.Parameters.AddWithValue("$word", simplified);
        using var reader = command.ExecuteReader();
        return reader.Read() ? (reader.GetInt32(0), reader.GetString(1), reader.GetString(2)) : null;
    }

    public void Save(IEnumerable<Answer> answers, IEnumerable<(string Word, string Reason)> failures, string model)
    {
        using var transaction = _connection.BeginTransaction();
        var now = DateTime.UtcNow.ToString("u");
        foreach (var answer in answers)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = """
                INSERT OR REPLACE INTO ai_glosses (word, senses_hash, best, best_sense, short, model, created)
                VALUES ($word, $hash, $best, $sense, $short, $model, $created);
                """;
            command.Parameters.AddWithValue("$word", answer.Word.Simplified);
            command.Parameters.AddWithValue("$hash", answer.Word.SensesHash);
            command.Parameters.AddWithValue("$best", answer.Best);
            command.Parameters.AddWithValue("$sense", answer.Word.Senses[answer.Best - 1]);
            command.Parameters.AddWithValue("$short", answer.Short);
            command.Parameters.AddWithValue("$model", model);
            command.Parameters.AddWithValue("$created", now);
            command.ExecuteNonQuery();
        }
        foreach (var (word, reason) in failures)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = "INSERT INTO ai_failures (word, reason, model, created) VALUES ($word, $reason, $model, $created);";
            command.Parameters.AddWithValue("$word", word);
            command.Parameters.AddWithValue("$reason", reason);
            command.Parameters.AddWithValue("$model", model);
            command.Parameters.AddWithValue("$created", now);
            command.ExecuteNonQuery();
        }
        transaction.Commit();
    }

    private void Execute(string sql)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    public void Dispose() => _connection.Dispose();
}
