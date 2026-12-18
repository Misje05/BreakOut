namespace Breakout.Core.Commands;

/// <summary>
/// Data carried by a Telegram inline-keyboard button: <c>action:argument</c>, e.g. <c>kjor:3</c> or <c>kjor:alle</c>.
/// Telegram limits callback data to 64 bytes, so it holds IDs, never names.
/// </summary>
public sealed record BotCallback(string Action, string Argument)
{
    public const int MaxBytes = 64;
    public const string Run = "kjor";
    public const string Pause = "pause";
    public const string Resume = "fortsett";
    /// <summary>Show current matches, replacing the button message (from /matcher).</summary>
    public const string Matches = "matcher";
    /// <summary>Show current matches as a new message, keeping the buttons (from /strategier).</summary>
    public const string ShowMatches = "treff";
    /// <summary>Choose another instrument group for a manual run: shows the call estimate and asks to confirm.</summary>
    public const string ChooseGroup = "gruppe";
    /// <summary>Confirmed: run all active strategies on the group in the argument.</summary>
    public const string RunGroup = "kjorgruppe";
    public const string Cancel = "avbryt";
    /// <summary>Argument for "all active strategies" (run or show matches).</summary>
    public const string AllActive = "alle";

    public override string ToString() => $"{Action}:{Argument}";

    public static BotCallback ForStrategy(string action, int strategyId) => new(action, strategyId.ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>Parses callback data; returns null for anything malformed (old buttons, foreign data).</summary>
    public static BotCallback? TryParse(string? data)
    {
        if (string.IsNullOrEmpty(data) || System.Text.Encoding.UTF8.GetByteCount(data) > MaxBytes) return null;
        var i = data.IndexOf(':');
        if (i <= 0 || i == data.Length - 1) return null;
        return new BotCallback(data[..i], data[(i + 1)..]);
    }

    public static BotCallback ForGroup(string action, Domain.ScreeningGroup group) => new(action, Domain.ScreeningGroups.Code(group));

    /// <summary>The argument as a screening group code (daily, saturday, sunday), or null.</summary>
    public Domain.ScreeningGroup? Group => Domain.ScreeningGroups.TryParseCode(Argument, out var g) ? g : null;

    /// <summary>The argument as a strategy ID, or null if it is not a positive integer.</summary>
    public int? StrategyId =>
        int.TryParse(Argument, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var id) && id > 0
            ? id
            : null;
}
