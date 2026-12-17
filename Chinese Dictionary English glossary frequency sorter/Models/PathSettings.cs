namespace Chinese_Dictionary_English_glossary_frequency_sorter.Models;

public sealed class PathSettings
{
    public string CedictInput { get; set; } = string.Empty;
    public string SqliteOutput { get; set; } = string.Empty;

    /// <summary>Optional word frequency list (rime-essay's essay.txt: word, tab, weight). Empty or missing = use CC-CEDICT word counts.</summary>
    public string FrequencyInput { get; set; } = string.Empty;

    /// <summary>Optional answers from the "AI Glosses" project. Empty or missing = not used.</summary>
    public string AiGlosses { get; set; } = string.Empty;
}
