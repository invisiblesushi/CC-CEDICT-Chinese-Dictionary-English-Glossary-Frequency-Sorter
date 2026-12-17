using System.Text;
using AI_Glosses;
using Microsoft.Extensions.Configuration;

// Asks a local AI model (Ollama) to pick, for the most common words, which CC-CEDICT meaning a learner needs and a
// 1-3 word short form (spec sections 8 and 13.2). Answers go to data/ai/ai_glosses.sqlite; the sorter merges them.
//
//   dotnet run --project "AI Glosses"                 the most common 300 words (pilot), then a review table
//   dotnet run --project "AI Glosses" -- --limit 20000 the full run (resumes; words already answered are skipped)
//   dotnet run --project "AI Glosses" -- --review     only write the review table

// Show Chinese in the Windows console (otherwise it prints "?").
Console.OutputEncoding = System.Text.Encoding.UTF8;

var configuration = new ConfigurationBuilder()
    .SetBasePath(AppContext.BaseDirectory)
    .AddJsonFile("appsettings.json", optional: false, reloadOnChange: false)
    .Build();
var paths = configuration.GetSection("Paths").Get<PathSettings>() ?? new PathSettings();
var ollama = configuration.GetSection("Ollama").Get<OllamaSettings>() ?? new OllamaSettings();
var limit = configuration.GetSection("Words").Get<WordSettings>()?.Limit ?? 300;
var reviewOnly = args.Contains("--review");
var limitIndex = Array.IndexOf(args, "--limit");
if (limitIndex >= 0 && limitIndex + 1 < args.Length && int.TryParse(args[limitIndex + 1], out var asked)) limit = asked;

var dictionaryPath = RepositoryPaths.Resolve(paths.Dictionary);
var frequencyPath = RepositoryPaths.Resolve(paths.Frequency);
foreach (var (file, what) in new[] { (dictionaryPath, "Run the sorter first."), (frequencyPath, "Put rime-essay's essay.txt there.") })
{
    if (File.Exists(file)) continue;
    Console.Error.WriteLine($"Not found: {file}. {what}");
    return 1;
}

var words = WordSource.MostCommon(dictionaryPath, frequencyPath, limit);
using var cache = new AnswerCache(RepositoryPaths.Resolve(paths.Cache));

if (!reviewOnly)
{
    // Saved answers that fail today's (stricter) checks are asked again.
    var forgotten = 0;
    foreach (var word in words)
    {
        var saved = cache.Get(word.Simplified);
        if (saved is null || AnswerChecker.Recheck(word, saved.Value.Best, saved.Value.Short) is null) continue;
        cache.Forget(word.Simplified);
        forgotten++;
    }
    if (forgotten > 0) Console.WriteLine($"{forgotten} saved answers fail the current checks; asking again.");
    var todo = words.Where(w => !cache.Has(w)).ToList();
    Console.WriteLine($"{words.Count} most common words; {words.Count - todo.Count} already answered; asking {ollama.Model} about {todo.Count}.");
    using var client = new OllamaClient(ollama);
    using var cancel = new CancellationTokenSource();
    Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancel.Cancel(); Console.WriteLine("Stopping after this batch…"); };

    // Ollama started by this program, with the GPU settings; restarted when it stops answering.
    var manage = ollama.ManageServer && ollama.Provider.Equals("ollama", StringComparison.OrdinalIgnoreCase);
    using var server = manage
        ? new OllamaServer(ollama, Path.Combine(Path.GetDirectoryName(RepositoryPaths.Resolve(paths.Cache))!, "ollama.log"))
        : null;
    if (server is not null && !await server.StartAsync(cancel.Token))
    {
        Console.Error.WriteLine($"Couldn't start Ollama ({ollama.OllamaPath} serve). Is it installed? Set Ollama:OllamaPath " +
                                "in appsettings.json if it isn't on the PATH, or ManageServer to false to start it yourself.");
        return 1;
    }
    var gpuChecked = false;

    int done = 0, failed = 0;
    var started = DateTime.UtcNow;
    foreach (var batch in todo.Chunk(Math.Max(1, ollama.BatchSize)))
    {
        if (cancel.IsCancellationRequested) break;
        string? reply = null;
        for (var attempt = 0; reply is null; attempt++)
        {
            try
            {
                reply = await client.AskAsync(batch, cancel.Token);
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
            {
                if (cancel.IsCancellationRequested) break;
                if (server is not null && attempt < ollama.MaxRestarts)
                {
                    Console.WriteLine($"  Ollama didn't answer ({e.Message}); restarting it ({attempt + 1} of {ollama.MaxRestarts}).");
                    if (await server.RestartAsync(cancel.Token)) continue;
                }
                Console.Error.WriteLine($"The model server at {ollama.Url} did not answer ({e.Message}). Is it running with {ollama.Model} " +
                                        "downloaded? (Ollama: ollama serve, ollama pull. Lemonade: lemonade status, lemonade pull.)");
                return 1;
            }
        }
        if (reply is null) break;
        if (server is not null && !gpuChecked)
        {
            // After the first answer the model is loaded: say where it runs.
            gpuChecked = true;
            var onGpu = await server.ModelOnGpuAsync();
            Console.WriteLine(onGpu switch
            {
                true => "  The model runs on the GPU.",
                false => "  Warning: the model runs on the CPU only (slow). Check ServerEnvironment and data/ai/ollama.log.",
                null => "  (Couldn't tell whether the model runs on the GPU.)",
            });
        }
        var (good, bad) = AnswerChecker.Check(batch, reply);
        cache.Save(good, bad, ollama.Model);
        done += good.Count;
        failed += bad.Count;
        var perWord = (DateTime.UtcNow - started).TotalSeconds / Math.Max(1, done + failed);
        Console.WriteLine($"  {done + failed}/{todo.Count} asked, {failed} rejected  (~{perWord:0.0} s/word, " +
                          $"{TimeSpan.FromSeconds(perWord * (todo.Count - done - failed)):hh\\:mm\\:ss} left)");
        foreach (var (word, reason) in bad.Take(3)) Console.WriteLine($"    rejected {word}: {reason}");
    }
    Console.WriteLine($"Answered {done}, rejected {failed} (rejected words keep the normal order; run again to retry them).");
}

// Review table (spec 8.6): what the keyboard shows now next to what the model picked.
var handPicked = ReadHandPicked(RepositoryPaths.Resolve(paths.CommonGlosses));
var reviewPath = RepositoryPaths.Resolve(paths.Review);
Directory.CreateDirectory(Path.GetDirectoryName(reviewPath)!);
using (var review = new StreamWriter(reviewPath, false, new UTF8Encoding(true)))
{
    review.WriteLine("rank\tword\tpinyin\tCC-CEDICT first meaning\thand-picked short\tAI meaning #\tAI meaning\tAI short");
    var rank = 0;
    foreach (var word in words)
    {
        rank++;
        var answer = cache.Get(word.Simplified);
        review.WriteLine(string.Join('\t', rank, word.Simplified, word.Pinyin, word.Senses[0],
            handPicked.GetValueOrDefault(word.Simplified, ""),
            answer?.Best.ToString() ?? "", answer?.BestSense ?? "", answer?.Short ?? ""));
    }
}
Console.WriteLine($"Review table: {reviewPath} (opens in Excel; hand-picked meanings win over the AI's in the sorter).");
return 0;

static Dictionary<string, string> ReadHandPicked(string path)
{
    var picked = new Dictionary<string, string>(StringComparer.Ordinal);
    if (!File.Exists(path)) return picked;
    foreach (var line in File.ReadLines(path, Encoding.UTF8))
    {
        if (line.Length == 0 || line[0] == '#') continue;
        var fields = line.Split('\t');
        if (fields.Length >= 2) picked.TryAdd(fields[0], fields[1]);
    }
    return picked;
}
