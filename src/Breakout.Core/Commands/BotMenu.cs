namespace Breakout.Core.Commands;

/// <summary>
/// The Telegram menu: inline menu buttons (<c>meny:&lt;item&gt;</c>), the persistent reply keyboard texts
/// and command-line parsing. Kept free of Telegram types so it can be unit tested.
/// </summary>
public static class BotMenu
{
    /// <summary>Callback action for all menu buttons, including «⬅️ Meny».</summary>
    public const string Action = "meny";

    /// <summary>Menu item that shows the menu itself («⬅️ Meny»).</summary>
    public const string Show = "vis";

    /// <summary>One inline menu button: its label, callback item and the command it stands for.</summary>
    public sealed record Item(string Label, string Code, string Command)
    {
        public string CallbackData => new BotCallback(Action, Code).ToString();
    }

    public static readonly Item Strategies = new("📋 Strategier", "strategier", "/strategier");
    public static readonly Item Matches = new("🎯 Treff nå", "matcher", "/matcher");
    public static readonly Item Signals = new("🔔 Signaler", "signaler", "/signaler");
    public static readonly Item Run = new("▶️ Kjør nå", "kjor", "/kjor");
    /// <summary>Submenu of «Strategier»: shown under the strategy list, not in the main menu.</summary>
    public static readonly Item Pause = new("⏸ Pause", "pause", "/pause");
    /// <summary>Submenu of «Strategier»: shown under the strategy list, not in the main menu.</summary>
    public static readonly Item Resume = new("▶️ Fortsett", "fortsett", "/fortsett");
    public static readonly Item Help = new("❓ Hjelp", "hjelp", "/hjelp");
    public static readonly Item Back = new("⬅️ Meny", Show, "/meny");

    /// <summary>Rows of the inline menu, as shown under /start, /meny and /hjelp.</summary>
    public static readonly IReadOnlyList<IReadOnlyList<Item>> Rows =
    [
        [Strategies, Matches],
        [Signals, Run],
        [Help],
    ];

    /// <summary>The «Strategier» submenu, under the strategy list.</summary>
    public static readonly IReadOnlyList<Item> StrategyActions = [Pause, Resume];

    private static readonly Item[] AllItems = [Strategies, Matches, Signals, Run, Pause, Resume, Help, Back];

    /// <summary>Texts of the persistent reply keyboard and the commands they stand for.</summary>
    public static readonly IReadOnlyList<(string Text, string Command)> KeyboardButtons =
    [
        ("Strategier", "/strategier"),
        ("Treff nå", "/matcher"),
        ("Signaler", "/signaler"),
        ("Meny", "/meny"),
    ];

    /// <summary>The command for a menu button press, or null when the callback is not a known menu item.</summary>
    public static string? TryParseCallback(BotCallback? callback) =>
        callback is { Action: Action }
            ? AllItems.FirstOrDefault(i => i.Code == callback.Argument)?.Command
            : null;

    /// <summary>The command for a reply-keyboard text (case and surrounding spaces ignored), or null.</summary>
    public static string? TryParseKeyboardText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var trimmed = text.Trim();
        foreach (var (label, command) in KeyboardButtons)
            if (string.Equals(label, trimmed, StringComparison.OrdinalIgnoreCase))
                return command;
        return null;
    }

    /// <summary>
    /// Splits a message into command and argument: <c>"/pause@BreakoutBot Fallen kjempe"</c> →
    /// <c>("/pause", "Fallen kjempe")</c>. Reply-keyboard texts become their command with no argument.
    /// </summary>
    public static (string Command, string Arg) ParseCommand(string text)
    {
        if (TryParseKeyboardText(text) is { } fromKeyboard) return (fromKeyboard, "");
        var parts = text.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var command = parts.Length == 0 ? "" : parts[0].Split('@')[0].ToLowerInvariant();
        return (command, parts.Length > 1 ? parts[1] : "");
    }
}
