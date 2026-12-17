using Microsoft.Data.Sqlite;

namespace Example_Sentences.Chinese;

/// <summary>The sorter's headwords (Simplified, with their Traditional form) for splitting sentences into words.</summary>
public sealed class WordDictionary
{
    private readonly Dictionary<string, string> _traditional = new(StringComparer.Ordinal);

    public int LongestWord { get; private set; }

    public static WordDictionary Load(string sqlitePath)
    {
        var dictionary = new WordDictionary();
        using var connection = new SqliteConnection($"Data Source={sqlitePath};Mode=ReadOnly;Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        // Rows with an empty simplified column are second Traditional forms of a headword (see the sorter's README).
        command.CommandText = "SELECT simplified, traditional FROM entries WHERE simplified <> '' ORDER BY rowid";
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var simplified = reader.GetString(0);
            dictionary._traditional.TryAdd(simplified, reader.GetString(1));
            dictionary.LongestWord = Math.Max(dictionary.LongestWord, simplified.Length);
        }
        return dictionary;
    }

    /// <summary>Every headword (Simplified).</summary>
    public IEnumerable<string> Words => _traditional.Keys;

    public bool IsWord(string simplified) => _traditional.ContainsKey(simplified);

    /// <summary>The headword's Traditional form as CC-CEDICT writes it.</summary>
    public string? TraditionalOf(string simplified) => _traditional.GetValueOrDefault(simplified);
}
