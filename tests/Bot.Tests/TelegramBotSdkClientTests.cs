using System.Net;
using System.Text;
using System.Text.Json;
using Bot.Telegram;
using Telegram.Bot;

namespace Bot.Tests;

public sealed class TelegramBotSdkClientTests
{
    [Theory]
    [InlineData(true, "sendRichMessage")]
    [InlineData(false, "sendMessage")]
    public async Task SendMessageAsync_UsesTheCorrectTelegramApiPayload(bool rich, string method)
    {
        using var transport = new HttpClient(new RequestHandler(async request =>
        {
            Assert.EndsWith("/" + method, request.RequestUri!.AbsolutePath, StringComparison.Ordinal);
            using var document = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
            var body = document.RootElement;
            Assert.Equal(1234, body.GetProperty("chat_id").GetInt64());
            if (rich)
            {
                Assert.Equal("# Heading", body.GetProperty("rich_message").GetProperty("markdown").GetString());
                Assert.False(body.TryGetProperty("parse_mode", out _));
            }
            else
            {
                Assert.Equal("**legacy**", body.GetProperty("text").GetString());
                Assert.Equal("MarkdownV2", body.GetProperty("parse_mode").GetString());
            }
        }));
        var client = new TelegramBotSdkClient(new TelegramBotClient("123456:TEST_TOKEN", transport));

        await client.SendMessageAsync(1234,
            rich ? TelegramOutgoingMessage.RichMarkdown("# Heading") : TelegramOutgoingMessage.MarkdownV2("**legacy**"),
            CancellationToken.None);
    }

    private sealed class RequestHandler(Func<HttpRequestMessage, Task> inspect) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await inspect(request);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """{"ok":true,"result":{"message_id":1,"date":0,"chat":{"id":1234,"type":"private"}}}""",
                    Encoding.UTF8,
                    "application/json")
            };
        }
    }
}
