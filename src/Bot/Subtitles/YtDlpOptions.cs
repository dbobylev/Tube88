namespace Bot.Subtitles;

public sealed class YtDlpOptions
{
    public string BinaryPath { get; set; } = "yt-dlp";
    public int TimeoutSeconds { get; set; } = 120;
    public string[] PreferredLanguages { get; set; } = ["ru.*", "en.*", "*"];
}
