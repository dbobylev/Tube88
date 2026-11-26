namespace Bot.Summary;

public sealed class OllamaOptions
{
    public string BaseUrl { get; set; } = "http://127.0.0.1:11434";
    public string Model { get; set; } = "llama3.1:8b";
    public string? ThinkingLevel { get; set; }
    public bool StripThinkingFromTelegram { get; set; }
    public int TimeoutSeconds { get; set; } = 120;
    public double Temperature { get; set; } = 0.2d;
    public int MaxInputBytes { get; set; } = 262_144;
    public int ContextTokens { get; set; } = 32_768;
    public int MaxOutputTokens { get; set; } = 6_144;
    public string? QwenTokenizerPath { get; set; }
    public int RetryCount { get; set; } = 2;
    public int RetryBaseDelayMs { get; set; } = 500;
}
