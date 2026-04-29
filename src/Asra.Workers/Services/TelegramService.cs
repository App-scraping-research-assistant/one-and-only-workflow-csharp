/*
 * <summary>Tiny Telegram Bot API wrapper using HttpClient.</summary>
 */

using System.Net.Http.Json;

namespace Asra.Workers.Services;

public class TelegramService
{
    private readonly IHttpClientFactory _factory;
    private readonly string _token;
    private readonly string _chat;

    public TelegramService(IHttpClientFactory factory)
    {
        _factory = factory;
        _token = Environment.GetEnvironmentVariable("TELEGRAM_BOT_TOKEN")
            ?? throw new InvalidOperationException("TELEGRAM_BOT_TOKEN is required");
        _chat = Environment.GetEnvironmentVariable("TELEGRAM_CHAT_ID")
            ?? throw new InvalidOperationException("TELEGRAM_CHAT_ID is required");
    }

    /// <summary>Sends a Markdown message.</summary>
    public async Task SendAsync(string text, string? chatId = null)
    {
        using var http = _factory.CreateClient();
        http.BaseAddress = new Uri($"https://api.telegram.org/bot{_token}/");
        var res = await http.PostAsJsonAsync("sendMessage", new
        {
            chat_id = chatId ?? _chat,
            text,
            parse_mode = "Markdown",
            disable_web_page_preview = false,
        });
        res.EnsureSuccessStatusCode();
    }
}
