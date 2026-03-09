using System.Net.Http.Json;
using System.Text.Json;

namespace Bot.Telegram;

public sealed class TelegramBotApiClient
{
    private readonly HttpClient _httpClient;
    private readonly string _baseUrl;

    public TelegramBotApiClient(HttpClient httpClient, string botToken)
    {
        _httpClient = httpClient;
        _baseUrl = $"https://api.telegram.org/bot{botToken}/";
    }

    public async Task<IReadOnlyList<TelegramUpdate>> GetUpdatesAsync(long? offset, int timeoutSeconds, CancellationToken cancellationToken)
    {
        var path = $"getUpdates?timeout={timeoutSeconds}";
        if (offset.HasValue)
        {
            path += $"&offset={offset.Value}";
        }

        using var response = await _httpClient.GetAsync(_baseUrl + path, cancellationToken);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        var parsed = await JsonSerializer.DeserializeAsync<TelegramApiResponse<List<TelegramUpdate>>>(stream, cancellationToken: cancellationToken);

        if (parsed is null || !parsed.Ok)
        {
            throw new InvalidOperationException(parsed?.Description ?? "Failed to read updates from Telegram API.");
        }

        return parsed.Result ?? [];
    }

    public async Task SendMessageAsync(long chatId, string text, CancellationToken cancellationToken)
    {
        var payload = new
        {
            chat_id = chatId,
            text
        };

        using var response = await _httpClient.PostAsJsonAsync(_baseUrl + "sendMessage", payload, cancellationToken);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        var parsed = await JsonSerializer.DeserializeAsync<TelegramApiResponse<object>>(stream, cancellationToken: cancellationToken);

        if (parsed is null || !parsed.Ok)
        {
            throw new InvalidOperationException(parsed?.Description ?? "Failed to send message to Telegram API.");
        }
    }
}
