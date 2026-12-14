using System.Text;
using Breakout.Core.Screening;
using Breakout.Infrastructure;
using Breakout.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Telegram.Bot;
using Telegram.Bot.Polling;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace Breakout.Worker;

/// <summary>
/// Telegram bot using long polling, so the host needs no open ports. Only whitelisted chat IDs are answered;
/// everything else is ignored silently.
/// </summary>
public sealed class TelegramBotService(
    ITelegramBotClient bot,
    IServiceScopeFactory scopes,
    IOptions<TelegramOptions> options,
    TimeProvider clock,
    ILogger<TelegramBotService> log) : BackgroundService
{
    private const string Help =
        "Breakout – kommandoer:\n" +
        "/strategier – vis strategier og regler\n" +
        "/signaler – siste signaler\n" +
        "/pause <strategi> – sett en strategi på pause\n" +
        "/fortsett <strategi> – aktiver en strategi igjen\n" +
        "/kjor – kjør screening nå\n\n" +
        "Breakout er et screeningverktøy og gir ikke investeringsråd.";

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var allowed = options.Value.ParsedChatIds;
        if (allowed.Count == 0)
            log.LogWarning("TELEGRAM_ALLOWED_CHAT_IDS is empty: the bot will ignore all messages. " +
                           "Send a message to the bot and check the log for your chat ID.");

        try
        {
            await bot.SetMyCommands(
            [
                new BotCommand { Command = "strategier", Description = "Vis strategier" },
                new BotCommand { Command = "signaler", Description = "Siste signaler" },
                new BotCommand { Command = "pause", Description = "Pause en strategi" },
                new BotCommand { Command = "fortsett", Description = "Aktiver en strategi" },
                new BotCommand { Command = "kjor", Description = "Kjør screening nå" },
            ], cancellationToken: ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning("Could not register bot commands: {Message}", ex.Message);
        }

        while (!ct.IsCancellationRequested)
        {
            try
            {
                await bot.ReceiveAsync(
                    HandleUpdate,
                    (_, ex, _) =>
                    {
                        log.LogWarning("Telegram polling error: {Message}", ex.Message);
                        return Task.CompletedTask;
                    },
                    new ReceiverOptions { AllowedUpdates = [UpdateType.Message], DropPendingUpdates = true },
                    ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogWarning("Telegram receiver stopped ({Message}); restarting in 10 s", ex.Message);
                await Task.Delay(TimeSpan.FromSeconds(10), ct);
            }
        }
    }

    private async Task HandleUpdate(ITelegramBotClient client, Update update, CancellationToken ct)
    {
        if (update.Message is not { Text: { } text } message) return;
        var chatId = message.Chat.Id;
        if (!options.Value.ParsedChatIds.Contains(chatId))
        {
            // Logged so the owner can find their own chat ID during setup. The message text is not logged.
            log.LogInformation("Ignored message from non-whitelisted chat {ChatId}", chatId);
            return;
        }

        var (command, arg) = Parse(text);
        string reply;
        try
        {
            reply = command switch
            {
                "/start" or "/hjelp" or "/help" => Help,
                "/strategier" => await ListStrategies(ct),
                "/signaler" => await ListSignals(ct),
                "/pause" => await SetActive(arg, false, ct),
                "/fortsett" => await SetActive(arg, true, ct),
                "/kjor" or "/kjør" => await RequestRun(ct),
                _ => "Ukjent kommando.\n\n" + Help,
            };
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogError(ex, "Telegram command {Command} failed", command);
            reply = "Noe gikk galt. Se loggen til workeren.";
        }

        await client.SendMessage(chatId, reply, cancellationToken: ct);
    }

    private static (string Command, string Arg) Parse(string text)
    {
        var parts = text.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        // "/pause@BreakoutBot Fallen kjempe" → "/pause"
        var command = parts.Length == 0 ? "" : parts[0].Split('@')[0].ToLowerInvariant();
        return (command, parts.Length > 1 ? parts[1] : "");
    }

    private async Task<string> ListStrategies(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BreakoutDbContext>();
        var strategies = await db.Strategies.Include(s => s.Conditions).OrderBy(s => s.Name).ToListAsync(ct);
        if (strategies.Count == 0) return "Ingen strategier ennå. Lag en i webappen.";

        var matching = await db.StrategyMatchStates.Where(s => s.IsMatching)
            .GroupBy(s => s.StrategyId).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);

        var sb = new StringBuilder("Strategier:");
        foreach (var s in strategies)
        {
            sb.Append($"\n\n{(s.IsActive ? "▶️" : "⏸")} {s.Name}");
            if (s.IsActive) sb.Append($" – {matching.GetValueOrDefault(s.Id)} treff nå");
            sb.Append($"\n{SignalFormatter.DescribeStrategy(s)}");
        }
        return sb.ToString();
    }

    private async Task<string> ListSignals(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BreakoutDbContext>();
        var signals = await db.Signals.OrderByDescending(s => s.TriggeredAt).Take(10).ToListAsync(ct);
        if (signals.Count == 0) return "Ingen signaler ennå.";
        return "Siste signaler:\n" + string.Join("\n", signals.Select(s => $"• {s.TradingDate:dd.MM}: {s.Message}"));
    }

    private async Task<string> SetActive(string name, bool active, CancellationToken ct)
    {
        var verb = active ? "fortsett" : "pause";
        if (string.IsNullOrWhiteSpace(name)) return $"Skriv navnet på strategien, f.eks. /{verb} Fallen kjempe";

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BreakoutDbContext>();
        var found = await StrategyCommands.FindByNameAsync(db, name, ct);
        switch (found.Count)
        {
            case 0: return $"Fant ingen strategi som heter «{name}». Se /strategier.";
            case > 1: return "Flere strategier passer:\n" + string.Join("\n", found.Select(s => "• " + s.Name)) + "\nSkriv hele navnet.";
        }

        var strategy = found[0];
        if (strategy.IsActive == active) return $"{strategy.Name} er allerede {(active ? "aktiv" : "pauset")}.";
        strategy.IsActive = active;
        strategy.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        return active ? $"▶️ {strategy.Name} er aktiv igjen." : $"⏸ {strategy.Name} er satt på pause.";
    }

    private async Task<string> RequestRun(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BreakoutDbContext>();
        StrategyCommands.RequestManualRun(db, clock);
        await db.SaveChangesAsync(ct);
        return "Screening er lagt i kø. Du får varsel hvis noe nytt matcher.";
    }
}
