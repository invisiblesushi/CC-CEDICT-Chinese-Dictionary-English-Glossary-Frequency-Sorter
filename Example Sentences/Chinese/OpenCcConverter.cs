using System.Text;

namespace Example_Sentences.Chinese;

/// <summary>
/// A small reader for OpenCC's text dictionaries (see OpenCC/README.md), doing what OpenCC's
/// s2tw and tw2s configurations do: longest-match phrases first, then characters, then the
/// Taiwan variants (裏 → 裡). Good enough for short example sentences.
/// </summary>
public sealed class OpenCcConverter
{
    private readonly Step[] _toTaiwan;
    private readonly Step[] _toSimplified;
    private readonly Step _taiwanVariants;
    private readonly HashSet<string> _onlySimplified;
    private readonly HashSet<string> _onlyTraditional;

    private OpenCcConverter(string folder)
    {
        Dictionary<string, string> Read(string name) => ReadDictionary(Path.Combine(folder, name));
        var stCharacters = Read("STCharacters.txt");
        var tsCharacters = Read("TSCharacters.txt");
        var twVariants = Read("TWVariants.txt");
        var twVariantsPhrases = Read("TWVariantsPhrases.txt");
        var twVariantsReverse = twVariants.GroupBy(p => p.Value).ToDictionary(g => g.Key, g => g.First().Key);

        _taiwanVariants = new Step(twVariantsPhrases, twVariants);
        _toTaiwan = new[] { new Step(Read("STPhrases.txt"), stCharacters), _taiwanVariants };
        _toSimplified = new[] { new Step(Read("TWVariantsRevPhrases.txt"), twVariantsReverse), new Step(Read("TSPhrases.txt"), tsCharacters) };
        _onlySimplified = stCharacters.Where(p => p.Key != p.Value).Select(p => p.Key).ToHashSet();
        _onlyTraditional = tsCharacters.Where(p => p.Key != p.Value).Select(p => p.Key).ToHashSet();
    }

    public static OpenCcConverter Load(string folder) => new(folder);

    /// <summary>True when [text] has more Traditional-only than Simplified-only characters.</summary>
    public bool LooksTraditional(string text)
    {
        int simplified = 0, traditional = 0;
        foreach (var c in TextElements(text))
        {
            if (_onlyTraditional.Contains(c)) traditional++;
            else if (_onlySimplified.Contains(c)) simplified++;
        }
        return traditional > simplified;
    }

    public string ToSimplified(string traditional) => _toSimplified.Aggregate(traditional, (text, step) => step.Convert(text));

    public string ToTaiwan(string simplified) => _toTaiwan.Aggregate(simplified, (text, step) => step.Convert(text));

    /// <summary>Traditional text in Taiwan's standard forms (裏 → 裡), otherwise as written.</summary>
    public string TaiwanForms(string traditional) => _taiwanVariants.Convert(traditional);

    /// <summary>One conversion step: phrases and characters, longest match first; the first listed value wins.</summary>
    private sealed class Step
    {
        private readonly Dictionary<string, string> _map = new(StringComparer.Ordinal);
        private readonly int _longest;

        public Step(params Dictionary<string, string>[] dictionaries)
        {
            foreach (var dictionary in dictionaries)
                foreach (var (key, value) in dictionary)
                    _map.TryAdd(key, value);
            _longest = _map.Keys.Select(k => k.Length).DefaultIfEmpty(1).Max();
        }

        public string Convert(string text)
        {
            var output = new StringBuilder(text.Length);
            var i = 0;
            while (i < text.Length)
            {
                var matched = false;
                for (var size = Math.Min(_longest, text.Length - i); size >= 1; size--)
                {
                    if (!_map.TryGetValue(text.Substring(i, size), out var value)) continue;
                    output.Append(value);
                    i += size;
                    matched = true;
                    break;
                }
                if (matched) continue;
                var step = char.IsHighSurrogate(text[i]) && i + 1 < text.Length ? 2 : 1;
                output.Append(text, i, step);
                i += step;
            }
            return output.ToString();
        }
    }

    private static Dictionary<string, string> ReadDictionary(string path)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in File.ReadLines(path, Encoding.UTF8))
        {
            if (line.Length == 0 || line[0] == '#') continue;
            var tab = line.IndexOf('\t');
            if (tab <= 0) continue;
            var values = line[(tab + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (values.Length > 0) map.TryAdd(line[..tab], values[0]);
        }
        return map;
    }

    private static IEnumerable<string> TextElements(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length) { yield return text.Substring(i++, 2); }
            else yield return text[i].ToString();
        }
    }
}
