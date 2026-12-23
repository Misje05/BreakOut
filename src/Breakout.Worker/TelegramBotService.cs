using System.Text;
using Breakout.Core.Commands;
using Breakout.Core.Domain;
using Breakout.Core.Screening;
using Breakout.Infrastructure;
using Breakout.Infrastructure.Data;
using Breakout.Infrastructure.Screening;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Telegram.Bot;
using Telegram.Bot.Polling;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.ReplyMarkups;

namespace Breakout.Worker;

/// <summary>
/// Telegram bot using long polling, so the host needs no open ports. Only whitelisted chat IDs are answered;
/// everything else is ignored silently. Commands that need a strategy show one inline button per strategy
/// when given no argument.
/// </summary>
public sealed class TelegramBotService(
    ITelegramBotClient bot,
    IServiceScopeFactory scopes,
    IOptions<TelegramOptions> options,
    TimeProvider clock,
    ILogger<TelegramBotService> log) : BackgroundService
{
    private const string Welcome =
        "Breakout følger strategiene dine og varsler når en aksje begynner å matche.\n" +
        "Velg under, eller bruk tastaturet nederst.";

    private const string Help =
        "Breakout – kommandoer:\n" +
        "/meny – vis menyen med knapper\n" +
        "/strategier – vis strategier og regler\n" +
        "/signaler – siste signaler\n" +
        "/matcher [strategi] – aksjer som matcher nå\n" +
        "/pause [strategi] – sett en strategi på pause\n" +
        "/fortsett [strategi] – aktiver en strategi igjen\n" +
        "/kjor [strategi] – kjør screening nå (dagens gruppe, eller velg gruppe)\n\n" +
        "Uten strategi får du knapper å velge fra. Tastaturet nederst («Strategier», «Treff nå», " +
        "«Signaler», «Meny») virker som kommandoene.\n\n" +
        "Breakout er et screeningverktøy og gir ikke investeringsråd.";

    /// <summary>Replies longer than this from a menu button go in a new message instead of replacing the menu.</summary>
    private const int MaxEditLength = 1500;

    /// <summary>One or more messages; the keyboard goes under the last one.</summary>
    private sealed record Reply(IReadOnlyList<string> Texts, InlineKeyboardMarkup? Keyboard = null, bool IsMenu = false)
    {
        public Reply(string text, InlineKeyboardMarkup? keyboard = null) : this([text], keyboard) { }
    }

    private static InlineKeyboardMarkup MenuKeyboard() => new(
        BotMenu.Rows.Select(row => row.Select(i => InlineKeyboardButton.WithCallbackData(i.Label, i.CallbackData)).ToArray()));

    private static Reply Menu(string text) => new([text], MenuKeyboard(), IsMenu: true);

    private static ReplyKeyboardMarkup PersistentKeyboard() => new(
        BotMenu.KeyboardButtons.Chunk(2).Select(row => row.Select(b => new KeyboardButton(b.Text)).ToArray()))
    {
        IsPersistent = true,
        ResizeKeyboard = true,
    };

    /// <summary>Adds «⬅️ Meny» as the last row, keeping any other buttons.</summary>
    private static InlineKeyboardMarkup WithBackButton(InlineKeyboardMarkup? keyboard)
    {
        var rows = keyboard?.InlineKeyboard.Select(r => r.ToArray()).ToList() ?? [];
        rows.Add([InlineKeyboardButton.WithCallbackData(BotMenu.Back.Label, BotMenu.Back.CallbackData)]);
        return new InlineKeyboardMarkup(rows);
    }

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
                new BotCommand { Command = "meny", Description = "Meny med knapper" },
                new BotCommand { Command = "strategier", Description = "Vis strategier" },
                new BotCommand { Command = "signaler", Description = "Siste signaler" },
                new BotCommand { Command = "matcher", Description = "Aksjer som matcher nå" },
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
                    new ReceiverOptions
                    {
                        AllowedUpdates = [UpdateType.Message, UpdateType.CallbackQuery],
                        DropPendingUpdates = true,
                    },
                    ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogWarning("Telegram receiver stopped ({Message}); restarting in 10 s", ex.Message);
                await Task.Delay(TimeSpan.FromSeconds(10), ct);
            }
        }
    }

    private Task HandleUpdate(ITelegramBotClient client, Update update, CancellationToken ct) => update switch
    {
        { Message: { Text: { } text } message } => HandleMessage(client, message, text, ct),
        { CallbackQuery: { } callback } => HandleCallback(client, callback, ct),
        _ => Task.CompletedTask,
    };

    private bool IsAllowed(long chatId, string kind)
    {
        if (options.Value.ParsedChatIds.Contains(chatId)) return true;
        // Logged so the owner can find their own chat ID during setup. The content is not logged.
        log.LogInformation("Ignored {Kind} from non-whitelisted chat {ChatId}", kind, chatId);
        return false;
    }

    private async Task HandleMessage(ITelegramBotClient client, Message message, string text, CancellationToken ct)
    {
        var chatId = message.Chat.Id;
        if (!IsAllowed(chatId, "message")) return;

        // Reply-keyboard texts ("Treff nå") are mapped to their command here.
        var (command, arg) = BotMenu.ParseCommand(text);
        if (command == "/start")
        {
            // A message can carry only one kind of keyboard: the persistent keyboard goes on the welcome,
            // the inline menu on the next message.
            await client.SendMessage(chatId, "Hei! " + Welcome, replyMarkup: PersistentKeyboard(), cancellationToken: ct);
            await client.SendMessage(chatId, "Hva vil du gjøre?", replyMarkup: MenuKeyboard(), cancellationToken: ct);
            return;
        }

        var reply = await RunCommand(command, arg, ct);
        for (var i = 0; i < reply.Texts.Count; i++)
            await client.SendMessage(chatId, reply.Texts[i],
                replyMarkup: i == reply.Texts.Count - 1 ? reply.Keyboard : null, cancellationToken: ct);
    }

    /// <summary>Runs a command as if typed; used by messages, keyboard texts and menu buttons.</summary>
    private async Task<Reply> RunCommand(string command, string arg, CancellationToken ct)
    {
        try
        {
            return command switch
            {
                "/start" or "/meny" or "/menu" => Menu(Welcome),
                "/hjelp" or "/help" => Menu(Help),
                "/strategier" => await ListStrategies(ct),
                "/signaler" => new Reply(await ListSignals(ct)),
                "/matcher" => await MatchesByName(arg, ct),
                "/pause" => await SetActiveByName(arg, false, ct),
                "/fortsett" => await SetActiveByName(arg, true, ct),
                "/kjor" or "/kjør" => await RunByName(arg, ct),
                _ => Menu("Ukjent kommando.\n\n" + Help),
            };
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogError(ex, "Telegram command {Command} failed", command);
            return new Reply("Noe gikk galt. Se loggen til workeren.");
        }
    }

    private async Task HandleCallback(ITelegramBotClient client, CallbackQuery callback, CancellationToken ct)
    {
        // Buttons only exist on messages the bot sent; fall back to the user ID (same as the chat ID in a private chat).
        var chatId = callback.Message?.Chat.Id ?? callback.From.Id;
        if (!IsAllowed(chatId, "button press"))
        {
            // Answer anyway so the client stops its loading spinner, but say nothing.
            await TryAnswer(client, callback.Id, null, ct);
            return;
        }

        var data = BotCallback.TryParse(callback.Data);
        var menuCommand = BotMenu.TryParseCallback(data);
        var isMatchList = data?.Action is BotCallback.Matches or BotCallback.ShowMatches || menuCommand == BotMenu.Matches.Command;
        // Buttons under /strategier stay usable; one-off choice prompts are replaced by the result.
        var replaceButtons = data?.Action != BotCallback.ShowMatches;
        Reply result;
        try
        {
            result = data switch
            {
                null => new Reply("Ukjent knapp. Prøv kommandoen på nytt."),
                _ when menuCommand is not null => await RunCommand(menuCommand, "", ct),
                { Action: BotCallback.Run, Argument: BotCallback.AllActive } => new Reply(await RequestRun(null, null, ct)),
                { Action: BotCallback.Run, StrategyId: { } id } => new Reply(await RunStrategy(id, ct)),
                { Action: BotCallback.Pause, StrategyId: { } id } => new Reply(await SetActiveById(id, false, ct)),
                { Action: BotCallback.Resume, StrategyId: { } id } => new Reply(await SetActiveById(id, true, ct)),
                { Action: BotCallback.Matches or BotCallback.ShowMatches, Argument: BotCallback.AllActive } => await ShowMatches(null, ct),
                { Action: BotCallback.Matches or BotCallback.ShowMatches, StrategyId: { } id } => await ShowMatches(id, ct),
                { Action: BotCallback.ChooseGroup, Group: { } g } => await ConfirmGroup(g, ct),
                { Action: BotCallback.RunGroup, Group: { } g } => new Reply(await RequestRun(null, g, ct)),
                { Action: BotCallback.Cancel } => new Reply("Avbrutt."),
                _ => new Reply("Ukjent knapp. Prøv kommandoen på nytt."),
            };
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogError(ex, "Telegram button {Action} failed", data?.Action);
            result = new Reply("Noe gikk galt. Se loggen til workeren.");
        }

        // Short status texts also go in the toast; match lists only in the chat.
        var toast = !isMatchList && menuCommand is null && result.Keyboard is null && result.Texts is [{ Length: <= 200 } only] ? only : null;
        await TryAnswer(client, callback.Id, toast, ct);

        // Every answer to a button gets «⬅️ Meny» at the bottom, so the menu is one tap away.
        if (!result.IsMenu) result = result with { Keyboard = WithBackButton(result.Keyboard) };

        // Long lists from the menu go in new messages and leave the menu in place.
        var isLong = result.Texts.Count > 1 || result.Texts[0].Length > MaxEditLength;
        if (menuCommand is not null && isLong) replaceButtons = false;

        var next = 0;
        // Replace the button message with the result so the same button cannot be pressed twice.
        if (replaceButtons && callback.Message is { } original)
        {
            try
            {
                await client.EditMessageText(original.Chat.Id, original.MessageId, result.Texts[0],
                    replyMarkup: result.Texts.Count == 1 ? result.Keyboard : null, cancellationToken: ct);
                next = 1;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogDebug("Could not edit button message: {Message}", ex.Message);
            }
        }
        for (var i = next; i < result.Texts.Count; i++)
            await client.SendMessage(chatId, result.Texts[i],
                replyMarkup: i == result.Texts.Count - 1 ? result.Keyboard : null, cancellationToken: ct);
    }

    private async Task TryAnswer(ITelegramBotClient client, string callbackId, string? text, CancellationToken ct)
    {
        try
        {
            await client.AnswerCallbackQuery(callbackId, text, cancellationToken: ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Expires after ~15 s; harmless.
            log.LogDebug("AnswerCallbackQuery failed: {Message}", ex.Message);
        }
    }

    private static InlineKeyboardMarkup StrategyButtons(IEnumerable<Strategy> strategies, string action, string? extraLabel = null, string? extraArgument = null)
    {
        var rows = strategies
            .Select(s => new[] { InlineKeyboardButton.WithCallbackData(s.Name, BotCallback.ForStrategy(action, s.Id).ToString()) })
            .ToList();
        if (extraLabel is not null && extraArgument is not null)
            rows.Add([InlineKeyboardButton.WithCallbackData(extraLabel, new BotCallback(action, extraArgument).ToString())]);
        return new InlineKeyboardMarkup(rows);
    }

    private async Task<Reply> ListStrategies(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BreakoutDbContext>();
        var strategies = await db.Strategies.Include(s => s.Conditions).OrderBy(s => s.Name).ToListAsync(ct);
        if (strategies.Count == 0) return new Reply("Ingen strategier ennå. Lag en i webappen.");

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

        // One "show matches" button per active strategy with at least one match.
        var buttons = strategies.Where(s => s.IsActive && matching.GetValueOrDefault(s.Id) > 0)
            .Select(s => new[]
            {
                InlineKeyboardButton.WithCallbackData($"🔎 Vis treff: {s.Name} ({matching[s.Id]})",
                    BotCallback.ForStrategy(BotCallback.ShowMatches, s.Id).ToString()),
            })
            .ToList();

        // Submenu: pause/resume, shown only when there is something to pause or resume.
        var actions = BotMenu.StrategyActions
            .Where(i => i == BotMenu.Pause ? strategies.Any(s => s.IsActive) : strategies.Any(s => !s.IsActive))
            .Select(i => InlineKeyboardButton.WithCallbackData(i.Label, i.CallbackData))
            .ToArray();
        if (actions.Length > 0) buttons.Add(actions);

        return new Reply(sb.ToString(), buttons.Count == 0 ? null : new InlineKeyboardMarkup(buttons));
    }

    private async Task<Reply> MatchesByName(string name, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<BreakoutDbContext>();
            var active = await db.Strategies.Where(s => s.IsActive).OrderBy(s => s.Name).ToListAsync(ct);
            if (active.Count == 0) return new Reply("Ingen aktive strategier. Aktiver en med /fortsett.");
            return new Reply("Hvilken strategi vil du se treff for?",
                StrategyButtons(active, BotCallback.Matches, "Alle aktive", BotCallback.AllActive));
        }

        List<Strategy> found;
        await using (var scope = scopes.CreateAsyncScope())
            found = await StrategyCommands.FindByNameAsync(scope.ServiceProvider.GetRequiredService<BreakoutDbContext>(), name, ct);
        return found.Count switch
        {
            0 => new Reply($"Fant ingen strategi som heter «{name}». Se /strategier."),
            > 1 => new Reply("Flere strategier passer. Velg én:", StrategyButtons(found, BotCallback.Matches)),
            _ => await ShowMatches(found[0].Id, ct),
        };
    }

    /// <summary>Current matches for one strategy, or all active ones when <paramref name="strategyId"/> is null.</summary>
    private async Task<Reply> ShowMatches(int? strategyId, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<CurrentMatchService>();
        if (strategyId is { } id)
        {
            var one = await service.GetAsync(id, ct);
            return one is null ? new Reply("Strategien finnes ikke lenger.") : new Reply(MatchListFormatter.Chunk([one.Format()]));
        }

        var all = await service.GetActiveAsync(ct);
        return all.Count == 0
            ? new Reply("Ingen aktive strategier. Aktiver en med /fortsett.")
            : new Reply(MatchListFormatter.Chunk(all.Select(m => m.Format())));
    }

    private async Task<string> ListSignals(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BreakoutDbContext>();
        var signals = await db.Signals.OrderByDescending(s => s.TriggeredAt).ThenByDescending(s => s.Id).Take(10).ToListAsync(ct);
        if (signals.Count == 0) return "Ingen signaler ennå.";
        // 📋 = part of a strategy's first overview, not a new breakout.
        return "Siste signaler:\n" + string.Join("\n", signals.Select(s => $"{(s.IsInitial ? "📋" : "•")} {s.TradingDate:dd.MM}: {s.Message}")) +
               (signals.Any(s => s.IsInitial) ? "\n\n📋 = første oversikt da strategien ble aktivert" : "");
    }

    private async Task<Reply> SetActiveByName(string name, bool active, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BreakoutDbContext>();

        if (string.IsNullOrWhiteSpace(name))
        {
            // Show only the strategies the command can change.
            var candidates = await db.Strategies.Where(s => s.IsActive != active).OrderBy(s => s.Name).ToListAsync(ct);
            if (candidates.Count == 0)
                return new Reply(active ? "Alle strategier er allerede aktive." : "Ingen aktive strategier å pause.");
            return new Reply(active ? "Hvilken strategi skal aktiveres?" : "Hvilken strategi skal på pause?",
                StrategyButtons(candidates, active ? BotCallback.Resume : BotCallback.Pause));
        }

        var found = await StrategyCommands.FindByNameAsync(db, name, ct);
        return found.Count switch
        {
            0 => new Reply($"Fant ingen strategi som heter «{name}». Se /strategier."),
            > 1 => new Reply("Flere strategier passer. Velg én:",
                StrategyButtons(found, active ? BotCallback.Resume : BotCallback.Pause)),
            _ => new Reply(await ApplyActive(db, found[0], active, ct)),
        };
    }

    private async Task<string> SetActiveById(int id, bool active, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BreakoutDbContext>();
        var strategy = await db.Strategies.FirstOrDefaultAsync(s => s.Id == id, ct);
        return strategy is null ? "Strategien finnes ikke lenger." : await ApplyActive(db, strategy, active, ct);
    }

    private async Task<string> ApplyActive(BreakoutDbContext db, Strategy strategy, bool active, CancellationToken ct)
    {
        if (strategy.IsActive == active) return $"{strategy.Name} er allerede {(active ? "aktiv" : "pauset")}.";
        strategy.IsActive = active;
        strategy.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        return active ? $"▶️ {strategy.Name} er aktiv igjen." : $"⏸ {strategy.Name} er satt på pause.";
    }

    private async Task<Reply> RunByName(string name, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BreakoutDbContext>();

        if (string.IsNullOrWhiteSpace(name))
        {
            var active = await db.Strategies.Where(s => s.IsActive).OrderBy(s => s.Name).ToListAsync(ct);
            if (active.Count == 0) return new Reply("Ingen aktive strategier. Aktiver en med /fortsett.");

            var estimator = scope.ServiceProvider.GetRequiredService<CallEstimator>();
            var today = estimator.TodayGroup();
            var estimate = await estimator.EstimateAsync(today, ct);
            var keyboard = StrategyButtons(active, BotCallback.Run, "Alle aktive", BotCallback.AllActive)
                .InlineKeyboard.Select(r => r.ToArray()).ToList();
            // Other groups run all active strategies after a confirmation showing the call estimate.
            keyboard.Add(ScreeningGroups.All
                .Select(g => InlineKeyboardButton.WithCallbackData(g.Label(), BotCallback.ForGroup(BotCallback.ChooseGroup, g).ToString()))
                .ToArray());
            return new Reply(
                $"Dagens gruppe er {today.Label().ToLowerInvariant()}.\n{estimate.Describe()}\n\n" +
                "Velg strategi for dagens gruppe, eller en gruppe nederst.",
                new InlineKeyboardMarkup(keyboard));
        }

        var found = await StrategyCommands.FindByNameAsync(db, name, ct);
        return found.Count switch
        {
            0 => new Reply($"Fant ingen strategi som heter «{name}». Se /strategier."),
            > 1 => new Reply("Flere strategier passer. Velg én:", StrategyButtons(found, BotCallback.Run)),
            _ => new Reply(await RunStrategy(found[0].Id, ct)),
        };
    }

    /// <summary>Asks to confirm a run of <paramref name="group"/>, showing calls needed and left today.</summary>
    private async Task<Reply> ConfirmGroup(ScreeningGroup group, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var estimate = await scope.ServiceProvider.GetRequiredService<CallEstimator>().EstimateAsync(group, ct);
        return new Reply($"Kjør alle aktive strategier for {group.GroupName()}?\n{estimate.Describe()}",
            new InlineKeyboardMarkup(new[]
            {
                InlineKeyboardButton.WithCallbackData($"Kjør {group.Label().ToLowerInvariant()}", BotCallback.ForGroup(BotCallback.RunGroup, group).ToString()),
                InlineKeyboardButton.WithCallbackData("Avbryt", new BotCallback(BotCallback.Cancel, "0").ToString()),
            }));
    }

    private async Task<string> RunStrategy(int id, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BreakoutDbContext>();
        var strategy = await db.Strategies.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (strategy is null) return "Strategien finnes ikke lenger.";
        // A paused strategy does not alert, so screening it would only be confusing.
        if (!strategy.IsActive) return $"{strategy.Name} er pauset. Aktiver den først med /fortsett.";
        return await RequestRun(strategy, null, ct);
    }

    /// <param name="group">Null means today's group.</param>
    private async Task<string> RequestRun(Strategy? strategy, ScreeningGroup? group, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BreakoutDbContext>();
        if (await db.ScreeningRuns.AnyAsync(r => r.Status == ScreeningRunStatus.Pending || r.Status == ScreeningRunStatus.Running, ct))
            return "En screening står allerede i kø eller kjører. Prøv igjen om litt.";

        var estimator = scope.ServiceProvider.GetRequiredService<CallEstimator>();
        var g = group ?? estimator.TodayGroup();
        var estimate = await estimator.EstimateAsync(g, ct);
        StrategyCommands.RequestManualRun(db, clock, g, strategy?.Id);
        await db.SaveChangesAsync(ct);
        var what = strategy is null ? "alle aktive strategier" : strategy.Name;
        return $"Screening av {what} for {g.GroupName()} er lagt i kø. Du får varsel hvis noe nytt matcher.\n{estimate.Describe()}";
    }
}
