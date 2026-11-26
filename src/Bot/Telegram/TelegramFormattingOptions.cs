namespace Bot.Telegram;

public enum SummaryDeliveryMode
{
    Legacy,
    Rich
}

public sealed class TelegramFormattingOptions
{
    public SummaryDeliveryMode SummaryDeliveryMode { get; set; } = SummaryDeliveryMode.Legacy;
    public string PythonBinaryPath { get; set; } = "python3";
    public string ScriptPath { get; set; } = "Tools/telegram_markdown_formatter.py";
    public int TimeoutSeconds { get; set; } = 30;
}
