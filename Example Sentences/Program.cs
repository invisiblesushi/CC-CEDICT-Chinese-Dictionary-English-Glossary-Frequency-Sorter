using ChineseTools;
using Example_Sentences;
using Example_Sentences.Chinese;
using Example_Sentences.Tatoeba;
using Microsoft.Extensions.Configuration;

// Builds examples.db: up to a few Tatoeba example sentences (Chinese + English) for each word in
// the sorter's dictionary. Run the sorter first (it makes cedict.sqlite). See README.md.

// Show Chinese in the Windows console (otherwise it prints "?").
Console.OutputEncoding = System.Text.Encoding.UTF8;

var configuration = new ConfigurationBuilder()
    .SetBasePath(AppContext.BaseDirectory)
    .AddJsonFile("appsettings.json", optional: false, reloadOnChange: false)
    .Build();
var paths = configuration.GetSection("Paths").Get<PathSettings>()
    ?? throw new InvalidOperationException("Paths settings are missing from appsettings.json.");
var selection = configuration.GetSection("Selection").Get<SelectionSettings>() ?? new SelectionSettings();

var tatoebaFolder = RepositoryPaths.Resolve(paths.TatoebaFolder);
var dictionaryPath = RepositoryPaths.Resolve(paths.Dictionary);
var outputPath = RepositoryPaths.Resolve(paths.Output);

var missing = TatoebaReader.RequiredFiles.Where(f => !File.Exists(Path.Combine(tatoebaFolder, f))).ToList();
if (missing.Count > 0)
{
    Console.Error.WriteLine($"Missing Tatoeba files in {tatoebaFolder}: {string.Join(", ", missing)}");
    Console.Error.WriteLine("Download them from https://downloads.tatoeba.org/exports/ (see README.md).");
    return 1;
}
if (!File.Exists(dictionaryPath))
{
    Console.Error.WriteLine($"Dictionary not found: {dictionaryPath}. Run the sorter first.");
    return 1;
}

string InFolder(string name) => Path.Combine(tatoebaFolder, name);

Console.WriteLine("Reading the dictionary...");
var dictionary = WordDictionary.Load(dictionaryPath);
var converter = OpenCcConverter.Load(Path.Combine(AppContext.BaseDirectory, "OpenCC"));

Console.WriteLine("Reading Tatoeba...");
var chinese = TatoebaReader.ReadSentences(InFolder(TatoebaReader.ChineseSentences));
var links = TatoebaReader.ReadLinks(InFolder(TatoebaReader.ChineseEnglishLinks));
var linkedEnglish = links.Values.SelectMany(l => l).ToHashSet();
var english = TatoebaReader.ReadSentences(InFolder(TatoebaReader.EnglishSentences), linkedEnglish.Contains);
var badlyTagged = TatoebaReader.ReadTagged(InFolder(TatoebaReader.ChineseTags), selection.ExcludedTags);
var nativeChinese = TatoebaReader.ReadNativeSpeakers(InFolder(TatoebaReader.UserLanguages), "cmn");
var nativeEnglish = TatoebaReader.ReadNativeSpeakers(InFolder(TatoebaReader.UserLanguages), "eng");

var jiebaPath = string.IsNullOrEmpty(paths.Jieba) ? null : RepositoryPaths.Resolve(paths.Jieba);
JiebaSegmenter? jieba = null;
if (jiebaPath is not null && File.Exists(jiebaPath))
{
    Console.WriteLine("Reading jieba's word list...");
    var countsPath = string.IsNullOrEmpty(paths.WordCounts) ? null : RepositoryPaths.Resolve(paths.WordCounts);
    var counts = countsPath is not null && File.Exists(countsPath) ? WordCounts.Load(countsPath) : null;
    jieba = JiebaSegmenter.Load(jiebaPath, dictionary.Words, counts);
}
else
{
    Console.WriteLine($"jieba's word list not found ({jiebaPath}); using the simple splitter. See README.md.");
}

var selector = new ExampleSelector(dictionary, converter, selection, jieba);
var examples = selector.Filter(chinese.Values, links, english, badlyTagged, nativeChinese, nativeEnglish);
var perWord = selector.PickPerWord(examples);

var exportDate = File.GetLastWriteTimeUtc(InFolder(TatoebaReader.ChineseSentences)).ToString("yyyy-MM-dd");
var (sentenceCount, wordCount) = ExampleWriter.Write(
    outputPath, perWord, word => new[] { dictionary.TraditionalOf(word), converter.ToTaiwan(word) },
    new Dictionary<string, string>
    {
        ["source"] = "Tatoeba (https://tatoeba.org), weekly export",
        ["tatoeba_files_downloaded"] = exportDate,
        ["license"] = "CC BY 2.0 FR (https://creativecommons.org/licenses/by/2.0/fr/). Credit each sentence's author.",
        ["attribution"] = "Show \"Tatoeba #<id> · <author>\" with a sentence; link to https://tatoeba.org/sentences/show/<id>",
        ["examples_per_word"] = selection.ExamplesPerWord.ToString(),
    });

Console.WriteLine($"Chinese sentences: {chinese.Count}, with English: {chinese.Keys.Count(links.ContainsKey)}");
foreach (var (reason, count) in selector.Rejected.OrderByDescending(p => p.Value))
    Console.WriteLine($"  left out, {reason}: {count}");
Console.WriteLine($"Kept {examples.Count} sentences; wrote {sentenceCount} example sentences for {wordCount} words to: {outputPath}");

if (!string.IsNullOrEmpty(paths.WordPairs))
{
    var pairsPath = RepositoryPaths.Resolve(paths.WordPairs);
    var pairs = WordPairCounter.Count(chinese.Values, badlyTagged, new Segmenter(dictionary, jieba), converter, selection);
    var written = WordPairCounter.Write(pairsPath, pairs, MinPairCount);
    Console.WriteLine($"Wrote {written} next-word pairs (seen {MinPairCount}+ times) to: {pairsPath}");
}
return 0;

partial class Program
{
    /// <summary>Pairs seen only once are mostly chance; they're left out.</summary>
    private const int MinPairCount = 2;
}
