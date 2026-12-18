using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AI_Glosses;

/// <summary>
/// Talks to the local model server, one chat request per batch of words: Ollama (https://ollama.com, /api/chat), or
/// an OpenAI-compatible server such as AMD Lemonade (https://lemonade-server.ai, /chat/completions), which runs
/// models on the Ryzen AI NPU, or a RunPod Serverless vLLM endpoint in the cloud
/// (https://api.runpod.ai/v2/ENDPOINT_ID/openai/v1, with the API key from an environment variable).
/// </summary>
public sealed class OllamaClient : IDisposable
{
    private readonly OllamaSettings settings;
    private readonly HttpClient _http;
    private readonly bool _openAi;

    public OllamaClient(OllamaSettings settings)
    {
        this.settings = settings;
        _openAi = settings.Provider.ToLowerInvariant() is "openai" or "lemonade" or "runpod";
        _http = new HttpClient
        {
            BaseAddress = new Uri(settings.Url.TrimEnd('/') + "/"),
            Timeout = TimeSpan.FromMinutes(settings.TimeoutMinutes),
        };
        // The key is read from the environment, never from appsettings.json, so it can't end up in git.
        var key = string.IsNullOrEmpty(settings.ApiKeyVariable) ? null : Environment.GetEnvironmentVariable(settings.ApiKeyVariable);
        if (!string.IsNullOrEmpty(key)) _http.DefaultRequestHeaders.Authorization = new("Bearer", key);
    }

    /// <summary>True if the API key environment variable is needed but missing.</summary>
    public bool MissingApiKey => settings.Provider.Equals("runpod", StringComparison.OrdinalIgnoreCase)
                                 && _http.DefaultRequestHeaders.Authorization is null;

    public const string SystemPrompt = """
        You help build the dictionary of a keyboard for learners of Mandarin Chinese.
        For each word you get its pinyin and its English meanings from the CC-CEDICT dictionary, numbered from 1.
        For each word, answer:
        - "best": the number of the meaning a learner most likely means when typing this word in everyday modern Mandarin.
        - "short": 1 to 3 English words for that meaning, shown under the word on the keyboard ("to", "a", "an" and
          "the" don't count, so "to open a business" is fine). Four-character words (idioms) may use 4 words. Take it from the chosen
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
        var openAi = _openAi;
        var request = openAi
            ? new JsonObject { ["model"] = settings.Model, ["stream"] = false, ["temperature"] = 0, ["messages"] = messages }
            : new JsonObject
            {
                ["model"] = settings.Model, ["stream"] = false, ["format"] = "json",
                // An explicit context size: Ollama's default can be as small as 4096 tokens, and a batch that doesn't
                // fit loses the start of the conversation, i.e. the instructions (then answers get long and are rejected).
                ["options"] = new JsonObject { ["temperature"] = 0, ["num_ctx"] = settings.ContextLength }, ["messages"] = messages,
            };
        if (settings.Provider.Equals("runpod", StringComparison.OrdinalIgnoreCase))
        {
            request["response_format"] = new JsonObject { ["type"] = "json_object" };
        }
        using var content = new StringContent(request.ToJsonString(), System.Text.Encoding.UTF8, "application/json");
        using var response = await _http.PostAsync(openAi ? "chat/completions" : "api/chat", content, cancel);
        if (!response.IsSuccessStatusCode)
        {
            // Show the server's own error text (e.g. Ollama's reason for a 500), not just the code.
            var error = (await response.Content.ReadAsStringAsync(cancel)).Trim();
            if (error.Length > 300) error = error[..300] + "…";
            throw new HttpRequestException($"{(int)response.StatusCode} {response.ReasonPhrase}: {error}", null, response.StatusCode);
        }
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
