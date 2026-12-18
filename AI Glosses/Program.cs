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
    // One or more model servers (e.g. this laptop's GPU and a RunPod endpoint) work through one shared queue:
    // each takes the next batch when it's free, so a faster server simply does more.
    var serverSettings = configuration.GetSection("Servers").Get<List<OllamaSettings>>() is { Count: > 0 } listed
        ? listed
        : [ollama];
    Console.WriteLine($"{words.Count} most common words; {words.Count - todo.Count} already answered; asking about {todo.Count} " +
                      $"on {string.Join(" and ", serverSettings.Select(Name))}.");
    using var cancel = new CancellationTokenSource();
    Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancel.Cancel(); Console.WriteLine("Stopping after the batches being asked…"); };

    var queue = new System.Collections.Concurrent.ConcurrentQueue<Word[]>(todo.Chunk(Math.Max(1, ollama.BatchSize)));
    int done = 0, failed = 0;
    var started = DateTime.UtcNow;
    var saving = new object();
    var logDir = Path.GetDirectoryName(RepositoryPaths.Resolve(paths.Cache))!;
    var disposables = new List<IDisposable>();
    var workers = new List<Task>();
    var serverWork = new List<(Func<Task> Work, int Parallel)>();
    foreach (var settings in serverSettings)
    {
        var name = Name(settings);
        var client = new OllamaClient(settings);
        disposables.Add(client);
        if (client.MissingApiKey)
        {
            Console.Error.WriteLine($"[{name}] needs an API key: set the environment variable {settings.ApiKeyVariable} " +
                                    "(RunPod → Settings → API Keys). Skipping it.");
            continue;
        }
        // Ollama started by this program, with the GPU settings; restarted when it stops answering.
        OllamaServer? server = null;
        if (settings.ManageServer && settings.Provider.Equals("ollama", StringComparison.OrdinalIgnoreCase))
        {
            server = new OllamaServer(settings, Path.Combine(logDir, "ollama.log"));
            disposables.Add(server);
            if (!await server.StartAsync(cancel.Token))
            {
                Console.Error.WriteLine($"[{name}] couldn't start Ollama ({settings.OllamaPath} serve). Is it installed? Set " +
                                        "OllamaPath if it isn't on the PATH, or ManageServer to false to start it yourself. Skipping it.");
                continue;
            }
        }
        var restarting = new SemaphoreSlim(1, 1);
        var gpuChecked = server is null;
        serverWork.Add((async () =>
            {
                while (!cancel.IsCancellationRequested && queue.TryDequeue(out var batch))
                {
                    string? reply = null;
                    for (var attempt = 0; reply is null && !cancel.IsCancellationRequested; attempt++)
                    {
                        try
                        {
                            reply = await client.AskAsync(batch, cancel.Token);
                        }
                        catch (HttpRequestException e) when (e.StatusCode is not null && attempt >= ServerErrorTries - 1)
                        {
                            // The server answers, but fails on this batch every time (a 500 etc.): waiting won't help.
                            // Split the batch so the other words still get answered; a single word is rejected.
                            if (batch.Length > 1)
                            {
                                Console.WriteLine($"  [{name}] server error on a batch of {batch.Length} ({e.Message}); splitting it.");
                                queue.Enqueue(batch[..(batch.Length / 2)]);
                                queue.Enqueue(batch[(batch.Length / 2)..]);
                            }
                            else
                            {
                                Console.WriteLine($"    rejected {batch[0].Simplified}: server error ({e.Message})");
                                lock (saving)
                                {
                                    cache.Save([], [(batch[0].Simplified, $"server error: {e.Message}")], settings.Model);
                                    failed++;
                                }
                            }
                            break;
                        }
                        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
                        {
                            if (cancel.IsCancellationRequested) break;
                            if (attempt >= settings.MaxRestarts)
                            {
                                // Give up on this server; the batch goes back for the others.
                                Console.Error.WriteLine($"[{name}] did not answer ({e.Message}); stopping this server. " +
                                                        "Is it running, and is the model name right?");
                                queue.Enqueue(batch);
                                return;
                            }
                            if (server is not null)
                            {
                                Console.WriteLine($"  [{name}] didn't answer ({e.Message}); restarting Ollama ({attempt + 1}).");
                                await restarting.WaitAsync(CancellationToken.None);
                                try { await server.RestartAsync(cancel.Token); }
                                finally { restarting.Release(); }
                            }
                            else
                            {
                                // A cloud server: often a cold start or a busy worker. Wait and ask again.
                                Console.WriteLine($"  [{name}] no answer ({e.Message}); asking again in 30 s ({attempt + 1}).");
                                await Task.Delay(TimeSpan.FromSeconds(30), cancel.Token).ContinueWith(_ => { });
                            }
                        }
                    }
                    if (reply is null)
                    {
                        if (!cancel.IsCancellationRequested) continue; // split or rejected after server errors
                        queue.Enqueue(batch); // stopped with Ctrl+C: not answered, asked next run
                        return;
                    }
                    var (good, bad) = AnswerChecker.Check(batch, reply);
                    lock (saving)
                    {
                        cache.Save(good, bad, settings.Model);
                        done += good.Count;
                        failed += bad.Count;
                        var perWord = (DateTime.UtcNow - started).TotalSeconds / Math.Max(1, done + failed);
                        Console.WriteLine($"  [{name}] {done + failed}/{todo.Count} asked, {failed} rejected  (~{perWord:0.00} s/word, " +
                                          $"{TimeSpan.FromSeconds(perWord * (todo.Count - done - failed)):hh\\:mm\\:ss} left)");
                        foreach (var (word, reason) in bad.Take(3)) Console.WriteLine($"    rejected {word}: {reason}");
                    }
                    if (!gpuChecked && server is not null)
                    {
                        gpuChecked = true;
                        var onGpu = await server.ModelOnGpuAsync();
                        Console.WriteLine(onGpu switch
                        {
                            true => $"  [{name}] the model runs on the GPU.",
                            false => $"  [{name}] warning: the model runs on the CPU only (slow). Check ServerEnvironment and data/ai/ollama.log.",
                            null => $"  [{name}] (couldn't tell whether the model runs on the GPU.)",
                        });
                    }
                }
            }, Math.Max(1, settings.Parallel)));
    }
    if (serverWork.Count == 0)
    {
        Console.Error.WriteLine("No model server could be used; nothing was asked.");
        return 1;
    }
    // Rounds: rejected words are asked again (answers vary), until a round gets no new answers or Rounds is
    // reached. Some words (long idioms) will always be rejected; they keep CC-CEDICT's order.
    for (var round = 1; round <= Math.Max(1, ollama.Rounds); round++)
    {
        if (round > 1)
        {
            todo = words.Where(w => !cache.Has(w)).ToList();
            if (todo.Count == 0) break;
            Console.WriteLine($"Round {round}: asking again about {todo.Count} rejected words.");
            queue = new System.Collections.Concurrent.ConcurrentQueue<Word[]>(todo.Chunk(Math.Max(1, ollama.BatchSize)));
            done = failed = 0;
            started = DateTime.UtcNow;
        }
        workers = serverWork.SelectMany(s => Enumerable.Range(0, s.Parallel).Select(_ => Task.Run(s.Work))).ToList();
        await Task.WhenAll(workers);
        Console.WriteLine($"Round {round}: answered {done}, rejected {failed}.");
        if (cancel.IsCancellationRequested || !queue.IsEmpty || done == 0) break;
    }
    foreach (var d in disposables) d.Dispose();
    if (!queue.IsEmpty && !cancel.IsCancellationRequested)
    {
        Console.Error.WriteLine($"{queue.Count} batches weren't answered (every server stopped). Run again to continue.");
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

// A server's name in the output: its Name setting, else "local GPU" or the provider.
static string Name(OllamaSettings settings) =>
    !string.IsNullOrEmpty(settings.Name) ? settings.Name
    : settings.Provider.Equals("ollama", StringComparison.OrdinalIgnoreCase) ? "local GPU" : settings.Provider;

partial class Program
{
    /// <summary>Tries for a batch that gets a server error (500 etc.) before it's split.</summary>
    private const int ServerErrorTries = 2;
}
