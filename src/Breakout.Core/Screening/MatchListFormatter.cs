using System.Text;
using Breakout.Core.Domain;

namespace Breakout.Core.Screening;

/// <summary>A stock that matches a strategy right now, with fresh actual values and the date it started matching.</summary>
/// <param name="PriceDate">Date of the bar the values were computed from (null if prices are missing or too old).</param>
public sealed record CurrentMatch(Instrument Instrument, EvaluationResult Result, DateOnly Since, DateOnly? PriceDate = null);

/// <summary>Text for "what matches right now" (Telegram /matcher).</summary>
public static class MatchListFormatter
{
    public const int MaxLines = 40;
    /// <summary>Telegram's limit is 4096 characters; keep a margin.</summary>
    public const int MaxMessageLength = 4000;

    public static string Format(string strategyName, bool isActive, bool hasRun, IReadOnlyList<CurrentMatch> matches)
    {
        if (!hasRun)
            return isActive
                ? $"⏳ {strategyName} har ikke kjørt ennå. Treffene vises etter neste screening (/kjor)."
                : $"⏸ {strategyName} er pauset og har ikke kjørt ennå.";

        var pausedNote = isActive ? "" : " (pauset, viser treff fra siste kjøring)";
        if (matches.Count == 0) return $"Ingen aksjer matcher {strategyName} nå.{pausedNote}";

        var sb = new StringBuilder($"🎯 {strategyName}: {matches.Count} treff{pausedNote}");
        foreach (var m in matches.OrderBy(m => m.Instrument.Ticker, StringComparer.Ordinal).Take(MaxLines))
        {
            sb.Append("\n• ").Append(SignalFormatter.FormatMatch(m.Instrument, m.Result))
              .Append(" · matcher siden ").Append(m.Since.ToString("dd.MM", System.Globalization.CultureInfo.InvariantCulture));
            // Weekend stocks are only updated once a week: show how old the price is.
            if (m.Instrument.ScreeningGroup != ScreeningGroup.Daily && m.PriceDate is { } d)
                sb.Append(" · kurs fra ").Append(d.ToString("dd.MM", System.Globalization.CultureInfo.InvariantCulture));
        }
        if (matches.Count > MaxLines) sb.Append($"\n… og {matches.Count - MaxLines} til (se webappen).");
        return sb.ToString();
    }

    /// <summary>
    /// Packs text blocks (one per strategy) into as few messages as possible, each at most <paramref name="maxLength"/>
    /// characters. A block that is too long on its own is split on line breaks.
    /// </summary>
    public static IReadOnlyList<string> Chunk(IEnumerable<string> blocks, int maxLength = MaxMessageLength)
    {
        var messages = new List<string>();
        var current = new StringBuilder();

        void Add(string piece, string separator)
        {
            if (current.Length > 0 && current.Length + separator.Length + piece.Length > maxLength)
            {
                messages.Add(current.ToString());
                current.Clear();
            }
            if (current.Length > 0) current.Append(separator);
            current.Append(piece.Length > maxLength ? piece[..maxLength] : piece);
        }

        foreach (var block in blocks)
        {
            if (block.Length <= maxLength) { Add(block, "\n\n"); continue; }
            var first = true;
            foreach (var line in block.Split('\n'))
            {
                Add(line, first ? "\n\n" : "\n");
                first = false;
            }
        }
        if (current.Length > 0) messages.Add(current.ToString());
        return messages;
    }
}
