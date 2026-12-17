using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AI_Glosses;

/// <summary>
/// Talks to the local model server, one chat request per batch of words: Ollama (https://ollama.com, /api/chat), or
/// an OpenAI-compatible server such as AMD Lemonade (https://lemonade-server.ai, /chat/completions), which runs
/// models on the Ryzen AI NPU.
/// </summary>
public sealed class OllamaClient(OllamaSettings settings) : IDisposable
{
    private readonly HttpClient _http = new()
    {
        BaseAddress = new Uri(settings.Url.TrimEnd('/') + "/"),
        Timeout = TimeSpan.FromMinutes(settings.TimeoutMinutes),
    };

    public const string SystemPrompt = """
        You help build the dictionary of a keyboard for learners of Mandarin Chinese.
        For each word you get its pinyin and its English meanings from the CC-CEDICT dictionary, numbered from 1.
        For each word, answer:
        - "best": the number of the meaning a learner most likely means when typing this word in everyday modern Mandarin.
        - "short": 1 to 3 English words for that meaning, shown under the word on the keyboard. Take it from the chosen
          meaning; never add a meaning that is not in the list. For grammar words, describe what they do in brackets,
          e.g. "(completed action)" or "(question particle)".
        The meanings are NOT sorted by how common they are, so don't just take number 1. Never choose a meaning that is
        only a pronunciation note ("also pr. ...", "Taiwan pr. ..."), a variant note, a classifier list ("CL: ...")
        or a person's name, unless it is the only one.
        Write the short meaning in plain English a learner understands: verbs start with "to" ("to know"), no
        grammar jargon like "final particle" or "structural particle".
        Reply with JSON only, one answer per word in the same order:
        {"answers":[{"word":"<the word>","best":<number>,"short":"<short meaning>"}]}
        """;

    /// <summary>Asks about [words]; returns the model's raw reply (JSON text).</summary>
    public async Task<string> AskAsync(IReadOnlyList<Word> words, CancellationToken cancel)
    {
        var batch = new JsonArray(words.Select(w => (JsonNode)new JsonObject
        {
            ["word"] = w.Simplified,
            ["pinyin"] = w.Pinyin,
            ["meanings"] = new JsonArray(w.Senses.Take(MaxSenses).Select((s, i) => (JsonNode)JsonValue.Create($"{i + 1}. {s}")!).ToArray()),
        }).ToArray());
        var messages = new JsonArray(
            new JsonObject { ["role"] = "system", ["content"] = SystemPrompt },
            new JsonObject { ["role"] = "user", ["content"] = new JsonObject { ["words"] = batch }.ToJsonString(Unescaped) });
        var openAi = settings.Provider.Equals("openai", StringComparison.OrdinalIgnoreCase)
                     || settings.Provider.Equals("lemonade", StringComparison.OrdinalIgnoreCase);
        var request = openAi
            ? new JsonObject { ["model"] = settings.Model, ["stream"] = false, ["temperature"] = 0, ["messages"] = messages }
            : new JsonObject
            {
                ["model"] = settings.Model, ["stream"] = false, ["format"] = "json",
                ["options"] = new JsonObject { ["temperature"] = 0 }, ["messages"] = messages,
            };
        using var content = new StringContent(request.ToJsonString(), System.Text.Encoding.UTF8, "application/json");
        using var response = await _http.PostAsync(openAi ? "chat/completions" : "api/chat", content, cancel);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonObject>(cancel);
        var reply = openAi
            ? body?["choices"]?[0]?["message"]?["content"]?.GetValue<string>()
            : body?["message"]?["content"]?.GetValue<string>();
        return JsonPart(reply ?? string.Empty);
    }

    /// <summary>The JSON in a reply, without ```json fences or words around it (servers without a JSON mode add them).</summary>
    public static string JsonPart(string reply)
    {
        var start = reply.IndexOf('{');
        var end = reply.LastIndexOf('}');
        return start >= 0 && end > start ? reply[start..(end + 1)] : reply;
    }

    /// <summary>Meanings offered per word (CC-CEDICT lists up to 30 for some characters; the first ones matter).</summary>
    public const int MaxSenses = 12;

    private static readonly JsonSerializerOptions Unescaped = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public void Dispose() => _http.Dispose();
}
