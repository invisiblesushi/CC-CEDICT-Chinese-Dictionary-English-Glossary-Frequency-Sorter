using System.Text;
using ICSharpCode.SharpZipLib.BZip2;
using ICSharpCode.SharpZipLib.Tar;

namespace Example_Sentences.Tatoeba;

public sealed record TatoebaSentence(long Id, string Text, string Author);

/// <summary>Reads Tatoeba's weekly exports straight from their .bz2 files (https://tatoeba.org/downloads).</summary>
public static class TatoebaReader
{
    public const string ChineseSentences = "cmn_sentences_detailed.tsv.bz2";
    public const string EnglishSentences = "eng_sentences_detailed.tsv.bz2";
    public const string ChineseEnglishLinks = "cmn-eng_links.tsv.bz2";
    public const string ChineseTags = "cmn_tags.tsv.bz2";
    public const string UserLanguages = "user_languages.tar.bz2";

    public static readonly string[] RequiredFiles =
        { ChineseSentences, EnglishSentences, ChineseEnglishLinks, ChineseTags, UserLanguages };

    /// <summary>Sentences file: id, language, text, author, added, modified. [keep] limits which ids are read.</summary>
    public static Dictionary<long, TatoebaSentence> ReadSentences(string path, Func<long, bool>? keep = null)
    {
        var sentences = new Dictionary<long, TatoebaSentence>();
        foreach (var fields in ReadTsv(path))
        {
            if (fields.Length < 4 || !long.TryParse(fields[0], out var id)) continue;
            if (keep is not null && !keep(id)) continue;
            sentences[id] = new TatoebaSentence(id, fields[2], NullIfMissing(fields[3]) ?? string.Empty);
        }
        return sentences;
    }

    /// <summary>Links file for one language pair: Chinese id, English id.</summary>
    public static Dictionary<long, List<long>> ReadLinks(string path)
    {
        var links = new Dictionary<long, List<long>>();
        foreach (var fields in ReadTsv(path))
        {
            if (fields.Length < 2 || !long.TryParse(fields[0], out var from) || !long.TryParse(fields[1], out var to)) continue;
            if (!links.TryGetValue(from, out var list)) links[from] = list = new List<long>();
            list.Add(to);
        }
        return links;
    }

    /// <summary>Tags file: sentence id, tag. Returns the ids that carry any of [tags].</summary>
    public static HashSet<long> ReadTagged(string path, IReadOnlyCollection<string> tags)
    {
        var wanted = new HashSet<string>(tags, StringComparer.OrdinalIgnoreCase);
        var ids = new HashSet<long>();
        foreach (var fields in ReadTsv(path))
        {
            if (fields.Length >= 2 && wanted.Contains(fields[1].Trim()) && long.TryParse(fields[0], out var id)) ids.Add(id);
        }
        return ids;
    }

    /// <summary>Users who say they are native speakers (skill level 5) of [language], from user_languages.csv in its archive.</summary>
    public static HashSet<string> ReadNativeSpeakers(string archivePath, string language)
    {
        var natives = new HashSet<string>(StringComparer.Ordinal);
        using var file = File.OpenRead(archivePath);
        using var bzip = new BZip2InputStream(file);
        using var tar = new TarInputStream(bzip, Encoding.UTF8);
        TarEntry? entry;
        while ((entry = tar.GetNextEntry()) is not null)
        {
            if (entry.IsDirectory || !entry.Name.EndsWith("user_languages.csv", StringComparison.Ordinal)) continue;
            using var reader = new StreamReader(tar, Encoding.UTF8, leaveOpen: true);
            string? line;
            while ((line = reader.ReadLine()) is not null)
            {
                var fields = line.Split('\t');
                if (fields.Length >= 3 && fields[0] == language && fields[1] == "5") natives.Add(fields[2]);
            }
            break;
        }
        return natives;
    }

    private static IEnumerable<string[]> ReadTsv(string path)
    {
        using var file = File.OpenRead(path);
        using var bzip = new BZip2InputStream(file);
        using var reader = new StreamReader(bzip, Encoding.UTF8);
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (line.Length > 0) yield return line.Split('\t');
        }
    }

    private static string? NullIfMissing(string value) => value is "\\N" or "" ? null : value;
}
