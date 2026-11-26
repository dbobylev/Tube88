using Bot.Summary;
using Bot.Telegram;
using Bot.Worker;
using Microsoft.Extensions.Configuration;

namespace Bot.Tests;

public sealed class ConfigurationLoadingTests
{
    [Fact]
    public void AppSettingsFromConfiguration_ReadsValuesFromConfiguration()
    {
        var path = CreateDotEnvFile(
            """
            TELEGRAM_BOT_TOKEN=token
            POSTGRES_CONNECTION_STRING=Host=db
            TELEGRAM_POLL_TIMEOUT_SECONDS=45
            POLL_ERROR_DELAY_SECONDS=5
            HTTP_TIMEOUT_SECONDS=90
            """);

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(Bot.Configuration.DotEnvLoader.Load(path))
            .Build();

        var settings = AppSettings.FromConfiguration(configuration);

        Assert.Equal("token", settings.TelegramBotToken);
        Assert.Equal("Host=db", settings.PostgresConnectionString);
        Assert.Equal(45, settings.PollTimeoutSeconds);
        Assert.Equal(5, settings.PollErrorDelaySeconds);
        Assert.Equal(90, settings.HttpTimeoutSeconds);
    }

    [Fact]
    public void OllamaOptions_Bind_UsesDotEnvStyleKeys()
    {
        var path = CreateDotEnvFile(
            """
            Ollama__BaseUrl=http://10.0.0.5:11434
            Ollama__Model=llama3.2:3b
            Ollama__StripThinkingFromTelegram=true
            Ollama__TimeoutSeconds=180
            Ollama__Temperature=0.4
            Ollama__MaxInputBytes=65536
            Ollama__RetryCount=4
            Ollama__RetryBaseDelayMs=750
            """);

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(Bot.Configuration.DotEnvLoader.Load(path))
            .Build();

        var options = new OllamaOptions();
        configuration.GetSection("Ollama").Bind(options);

        Assert.Equal("http://10.0.0.5:11434", options.BaseUrl);
        Assert.Equal("llama3.2:3b", options.Model);
        Assert.True(options.StripThinkingFromTelegram);
        Assert.Equal(180, options.TimeoutSeconds);
        Assert.Equal(0.4d, options.Temperature);
        Assert.Equal(65_536, options.MaxInputBytes);
        Assert.Equal(4, options.RetryCount);
        Assert.Equal(750, options.RetryBaseDelayMs);
    }

    [Fact]
    public void TelegramFormattingOptions_Bind_UsesDotEnvStyleKeys()
    {
        var path = CreateDotEnvFile(
            """
            TelegramFormatting__PythonBinaryPath=python
            TelegramFormatting__ScriptPath=Tools/custom_formatter.py
            TelegramFormatting__TimeoutSeconds=42
            TelegramFormatting__SummaryDeliveryMode=Rich
            """);

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(Bot.Configuration.DotEnvLoader.Load(path))
            .Build();

        var options = new TelegramFormattingOptions();
        configuration.GetSection("TelegramFormatting").Bind(options);
        Assert.Equal(SummaryDeliveryMode.Rich, options.SummaryDeliveryMode);

        Assert.Equal("python", options.PythonBinaryPath);
        Assert.Equal("Tools/custom_formatter.py", options.ScriptPath);
        Assert.Equal(42, options.TimeoutSeconds);
    }

    [Fact]
    public void WorkerOptions_Bind_UsesDotEnvStyleKeys()
    {
        var path = CreateDotEnvFile(
            """
            Worker__PollIntervalMs=1500
            Worker__BatchSize=4
            Worker__MaxRetryCount=9
            Worker__RetryBaseDelayMs=250
            Worker__MaxModelUnavailableWaitMs=123456
            """);

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(Bot.Configuration.DotEnvLoader.Load(path))
            .Build();

        var options = new WorkerOptions();
        configuration.GetSection("Worker").Bind(options);

        Assert.Equal(1500, options.PollIntervalMs);
        Assert.Equal(4, options.BatchSize);
        Assert.Equal(9, options.MaxRetryCount);
        Assert.Equal(250, options.RetryBaseDelayMs);
        Assert.Equal(123456, options.MaxModelUnavailableWaitMs);
    }

    private static string CreateDotEnvFile(string content)
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.env");
        File.WriteAllText(path, content.ReplaceLineEndings(Environment.NewLine));
        return path;
    }
}
