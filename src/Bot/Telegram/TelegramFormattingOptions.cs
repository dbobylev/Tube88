namespace Bot.Telegram;

public sealed class TelegramFormattingOptions
{
    public string PythonBinaryPath { get; set; } = "python3";
    public string ScriptPath { get; set; } = "Tools/telegram_markdown_formatter.py";
    public int TimeoutSeconds { get; set; } = 30;
}
