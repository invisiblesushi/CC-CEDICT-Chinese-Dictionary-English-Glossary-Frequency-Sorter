using Chinese_Dictionary_English_glossary_frequency_sorter.Configuration;
using Chinese_Dictionary_English_glossary_frequency_sorter.Database;
using Chinese_Dictionary_English_glossary_frequency_sorter.Models;
using Chinese_Dictionary_English_glossary_frequency_sorter.Parsing;
using Chinese_Dictionary_English_glossary_frequency_sorter.ProperNouns;
using Chinese_Dictionary_English_glossary_frequency_sorter.Sorting;
using Microsoft.Extensions.Configuration;

// Show Chinese in the Windows console (otherwise it prints "?").
Console.OutputEncoding = System.Text.Encoding.UTF8;

var configuration = new ConfigurationBuilder()
    .SetBasePath(AppContext.BaseDirectory)
    .AddJsonFile("appsettings.json", optional: false, reloadOnChange: false)
    .Build();

var paths = configuration.GetSection("Paths").Get<PathSettings>()
    ?? throw new InvalidOperationException("Paths settings are missing from appsettings.json.");

var cedictPath = AppConfiguration.ResolveRepositoryPath(paths.CedictInput);
var sqlitePath = AppConfiguration.ResolveRepositoryPath(paths.SqliteOutput);

if (!File.Exists(cedictPath))
{
    Console.Error.WriteLine($"CC-CEDICT file not found: {cedictPath}");
    return 1;
}

var parsedEntries = CedictParser.ParseFile(cedictPath).ToList();
if (parsedEntries.Count == 0)
{
    Console.Error.WriteLine($"No dictionary entries were parsed from: {cedictPath}");
    return 1;
}

var merged = CedictEntryMerger.MergeDuplicateWords(parsedEntries);

// Proper nouns (spec sections 5.4, 6.2, 6.3): clean CC-CEDICT references, tell places and surnames
// apart, put a place's English name first, and replace "see 深圳市" with what 深圳市 means.
var cleaned = merged
    .Select(entry => KindClassifier.WithKind(entry, entry.Kind, entry.Definitions
        .Select(gloss => ReferenceResolver.IsReference(gloss) ? gloss : GlossCleaner.CleanReferences(gloss))
        .ToList()))
    .Select(entry => KindClassifier.WithKind(entry, KindClassifier.Classify(entry)))
    .Select(PlaceNameFormatter.Format)
    .ToList();
var resolved = ReferenceResolver.Resolve(cleaned, out var resolvedCount);
var withPlaces = PlaceNameLearner.MarkPlaces(resolved, out var learnedPlaces)
    .Select(entry => KindClassifier.WithKind(entry, SurnameOrder.KindFor(entry)))
    .ToList();

var frequencyPath = string.IsNullOrWhiteSpace(paths.FrequencyInput) ? null : AppConfiguration.ResolveRepositoryPath(paths.FrequencyInput);
var usage = UsageFrequency.Load(frequencyPath, withPlaces);
usage.LearnVariantTargets(merged);
var entries = SimplifiedCanonicalAssigner.Assign(withPlaces, usage);

var aiPath = string.IsNullOrWhiteSpace(paths.AiGlosses) ? null : AppConfiguration.ResolveRepositoryPath(paths.AiGlosses);
CommonGlosses.AiAnswers = AiGlosses.Load(aiPath);
Console.WriteLine(CommonGlosses.AiAnswers.Count > 0
    ? $"Using {CommonGlosses.AiAnswers.Count} AI-chosen meanings from {Path.GetFileName(aiPath)}."
    : "No AI-chosen meanings (run the \"AI Glosses\" project to add them).");
SqliteWriter.WriteEntries(sqlitePath, entries);

var unmatched = CommonGlosses.Unmatched(entries).ToList();
Console.WriteLine($"Common-word meanings: {CommonGlosses.Count} words, {unmatched.Count} to check:");
foreach (var problem in unmatched)
    Console.WriteLine($"  {problem}");

Console.WriteLine($"Parsed {parsedEntries.Count} CC-CEDICT lines.");
Console.WriteLine($"Merged to {entries.Count} entries.");
Console.WriteLine($"Resolved \"see …\" references in {resolvedCount} entries; marked {learnedPlaces} more places.");
Console.WriteLine($"Main rows chosen by {usage.Source}.");
foreach (var group in entries.GroupBy(e => e.Kind).OrderBy(g => g.Key))
    Console.WriteLine($"  {group.Key}: {group.Count()}");
Console.WriteLine($"Wrote SQLite database to: {sqlitePath}");
return 0;
