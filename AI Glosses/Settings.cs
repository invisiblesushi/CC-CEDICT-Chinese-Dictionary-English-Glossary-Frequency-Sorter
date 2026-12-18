namespace AI_Glosses;

public sealed class PathSettings
{
    /// <summary>The sorter's output: words and their CC-CEDICT meanings.</summary>
    public string Dictionary { get; set; } = string.Empty;
    /// <summary>rime-essay's essay.txt: which words are most common (they are asked first).</summary>
    public string Frequency { get; set; } = string.Empty;
    /// <summary>The hand-picked list; shown next to the AI's answer in the review table.</summary>
    public string CommonGlosses { get; set; } = string.Empty;
    /// <summary>Answers are kept here between runs (never deleted by the builder).</summary>
    public string Cache { get; set; } = string.Empty;
    public string Review { get; set; } = string.Empty;
}

public sealed class OllamaSettings
{
    /// <summary>Shown in the output, e.g. "laptop" or "runpod". Empty: "local GPU" for Ollama, else the provider.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// "ollama" (Ollama's own API), "lemonade" / "openai" (an OpenAI-compatible server, e.g. AMD Lemonade), or
    /// "runpod" (a RunPod Serverless vLLM endpoint; Url https://api.runpod.ai/v2/ENDPOINT_ID/openai/v1).
    /// </summary>
    public string Provider { get; set; } = "ollama";
    /// <summary>Ollama: http://localhost:11434. Lemonade: http://localhost:13305/api/v1.</summary>
    public string Url { get; set; } = "http://localhost:11434";
    public string Model { get; set; } = "qwen2.5:7b";
    /// <summary>Words per request.</summary>
    public int BatchSize { get; set; } = 20;
    public int TimeoutMinutes { get; set; } = 10;
    /// <summary>Ollama: tokens the model sees per request (instructions + a batch of words). 8192 fits 20 words.</summary>
    public int ContextLength { get; set; } = 8192;

    /// <summary>
    /// Ollama only: start "ollama serve" with [ServerEnvironment] (stopping an Ollama already running
    /// without it, e.g. the tray app), and restart it when it stops answering.
    /// </summary>
    public bool ManageServer { get; set; } = true;
    /// <summary>The ollama program; "ollama" if it's on the PATH.</summary>
    public string OllamaPath { get; set; } = "ollama";
    /// <summary>Settings for the Ollama server; the defaults make it use an AMD integrated GPU.</summary>
    public Dictionary<string, string> ServerEnvironment { get; set; } = new()
    {
        ["OLLAMA_VULKAN"] = "1",
        ["OLLAMA_IGPU_ENABLE"] = "1",
    };
    /// <summary>How many times in a row to restart Ollama for one batch before giving up.</summary>
    public int MaxRestarts { get; set; } = 3;

    /// <summary>Name of the environment variable holding the API key (RunPod). The key itself is never in this file.</summary>
    public string ApiKeyVariable { get; set; } = "RUNPOD_API_KEY";
    /// <summary>
    /// Batches asked at the same time. 1 for a local model; a cloud GPU (RunPod, vLLM) answers several at once,
    /// so 4–8 there makes the run several times faster.
    /// </summary>
    public int Parallel { get; set; } = 1;

    /// <summary>
    /// Rounds per run: rejected words are asked again until a round gets no new answers, at most this many
    /// times. 1 = ask once. Set in the "Ollama" section.
    /// </summary>
    public int Rounds { get; set; } = 5;
}

public sealed class WordSettings
{
    /// <summary>How many of the most common words to cover (300 for the pilot, about 20000 for the full run).</summary>
    public int Limit { get; set; } = 300;
}
