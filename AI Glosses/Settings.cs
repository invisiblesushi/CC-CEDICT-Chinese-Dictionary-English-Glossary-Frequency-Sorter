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
    /// <summary>"ollama" (Ollama's own API) or "lemonade" / "openai" (an OpenAI-compatible server, e.g. AMD Lemonade).</summary>
    public string Provider { get; set; } = "ollama";
    /// <summary>Ollama: http://localhost:11434. Lemonade: http://localhost:13305/api/v1.</summary>
    public string Url { get; set; } = "http://localhost:11434";
    public string Model { get; set; } = "qwen2.5:7b";
    /// <summary>Words per request.</summary>
    public int BatchSize { get; set; } = 20;
    public int TimeoutMinutes { get; set; } = 10;
}

public sealed class WordSettings
{
    /// <summary>How many of the most common words to cover (300 for the pilot, about 20000 for the full run).</summary>
    public int Limit { get; set; } = 300;
}
