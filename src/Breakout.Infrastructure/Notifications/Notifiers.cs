using Breakout.Core;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Telegram.Bot;

namespace Breakout.Infrastructure.Notifications;

/// <summary>Sends alerts to every whitelisted Telegram chat.</summary>
public sealed class TelegramNotifier(ITelegramBotClient bot, IOptions<TelegramOptions> options, ILogger<TelegramNotifier> log) : INotifier
{
    // Telegram rejects messages longer than 4096 characters.
    private const int MaxLength = 4000;

    public async Task SendAsync(string message, CancellationToken ct)
    {
        var chats = options.Value.ParsedChatIds;
        if (chats.Count == 0)
        {
            log.LogWarning("Telegram is configured but no allowed chat IDs are set; alert not sent");
            return;
        }

        var text = message.Length > MaxLength ? message[..MaxLength] + "\n…" : message;
        foreach (var chatId in chats)
            await bot.SendMessage(chatId, text, cancellationToken: ct);
    }
}

/// <summary>Fallback when Telegram is not configured: alerts are only written to the log (and stored as signals).</summary>
public sealed class LogNotifier(ILogger<LogNotifier> log) : INotifier
{
    public Task SendAsync(string message, CancellationToken ct)
    {
        log.LogInformation("Alert (Telegram not configured):\n{Message}", message);
        return Task.CompletedTask;
    }
}
