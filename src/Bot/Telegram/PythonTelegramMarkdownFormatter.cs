using System.Text.Json;
using System.Text.Json.Serialization;
using Bot.Subtitles;
using Microsoft.Extensions.Options;

namespace Bot.Telegram;

public sealed class PythonTelegramMarkdownFormatter : ITelegramMarkdownFormatter
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly IExternalProcessRunner _processRunner;
    private readonly IOptions<TelegramFormattingOptions> _options;

    public PythonTelegramMarkdownFormatter(
        IExternalProcessRunner processRunner,
        IOptions<TelegramFormattingOptions> options)
    {
        _processRunner = processRunner;
        _options = options;
    }

    public async Task<IReadOnlyList<string>> FormatAsync(
        string markdown,
        int maxUtf16Length,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(markdown);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxUtf16Length);

        var options = Normalize(_options.Value);
        ProcessExecutionResult result;

        try
        {
            result = await _processRunner.RunAsync(
                options.PythonBinaryPath,
                ["-X", "utf8", ResolveScriptPath(options.ScriptPath)],
                TimeSpan.FromSeconds(options.TimeoutSeconds),
                cancellationToken,
                JsonSerializer.Serialize(
                    new FormatterRequest(markdown, maxUtf16Length),
                    SerializerOptions));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new TelegramMarkdownFormattingException(
                $"Telegram markdown formatter failed to start. {DescribeProcessFailure(options.PythonBinaryPath, ex)}",
                ex);
        }

        if (result.TimedOut)
        {
            throw new TelegramMarkdownFormattingException("Telegram markdown formatter timed out.");
        }

        if (result.ExitCode != 0)
        {
            var details = FirstNonEmpty(result.StandardError, result.StandardOutput);
            throw new TelegramMarkdownFormattingException(
                $"Telegram markdown formatter exited with code {result.ExitCode}: {details}");
        }

        FormatterResponse? response;
        try
        {
            response = JsonSerializer.Deserialize<FormatterResponse>(result.StandardOutput, SerializerOptions);
        }
        catch (JsonException ex)
        {
            throw new TelegramMarkdownFormattingException(
                "Telegram markdown formatter returned invalid JSON.",
                ex);
        }

        if (response?.Chunks is null || response.Chunks.Count == 0 || response.Chunks.Any(static chunk => chunk is null))
        {
            throw new TelegramMarkdownFormattingException(
                "Telegram markdown formatter returned no chunks.");
        }

        return response.Chunks.Cast<string>().ToArray();
    }

    private static TelegramFormattingOptions Normalize(TelegramFormattingOptions options)
    {
        return new TelegramFormattingOptions
        {
            PythonBinaryPath = string.IsNullOrWhiteSpace(options.PythonBinaryPath)
                ? (OperatingSystem.IsWindows() ? "python" : "python3")
                : options.PythonBinaryPath,
            ScriptPath = string.IsNullOrWhiteSpace(options.ScriptPath)
                ? "Tools/telegram_markdown_formatter.py"
                : options.ScriptPath,
            TimeoutSeconds = options.TimeoutSeconds <= 0 ? 30 : options.TimeoutSeconds
        };
    }

    private static string ResolveScriptPath(string scriptPath)
    {
        return Path.IsPathRooted(scriptPath)
            ? scriptPath
            : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, scriptPath));
    }

    private static string FirstNonEmpty(string? primary, string? secondary)
    {
        if (!string.IsNullOrWhiteSpace(primary))
        {
            return primary.Trim();
        }

        return string.IsNullOrWhiteSpace(secondary)
            ? "Unknown formatter failure."
            : secondary.Trim();
    }

    private static string DescribeProcessFailure(string binaryPath, Exception exception)
    {
        return $"Binary '{binaryPath}'. Cause: {GetInnermostMessage(exception)}";
    }

    private static string GetInnermostMessage(Exception exception)
    {
        var current = exception;
        while (current.InnerException is not null)
        {
            current = current.InnerException;
        }

        return current.Message;
    }

    private sealed record FormatterRequest(
        [property: JsonPropertyName("markdown")] string Markdown,
        [property: JsonPropertyName("max_utf16_len")] int MaxUtf16Len);

    private sealed record FormatterResponse(
        [property: JsonPropertyName("chunks")] IReadOnlyList<string?> Chunks);
}
