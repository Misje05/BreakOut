namespace Breakout.Core.Domain;

public sealed record UniverseRow(string Ticker, string Name, ScreeningGroup Group);

/// <summary>
/// Parses the universe CSV: <c>ticker,name[,group]</c>. The group column is optional (old files have none) and an empty
/// value means daily. Lines starting with # and blank lines are ignored; the first line is the header.
/// </summary>
public static class UniverseFile
{
    public sealed record Result(IReadOnlyList<UniverseRow> Rows, IReadOnlyList<string> Warnings);

    public static Result Parse(IEnumerable<string> lines)
    {
        var rows = new List<UniverseRow>();
        var warnings = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var hasGroup = false;
        var first = true;

        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (first)
            {
                first = false;
                hasGroup = line.Split(',').Any(h => h.Trim().Equals("group", StringComparison.OrdinalIgnoreCase));
                continue;
            }
            if (line.Length == 0 || line.StartsWith('#')) continue;

            var f = line.Split(',');
            if (f.Length < 2 || f[0].Trim().Length == 0) { warnings.Add($"Ugyldig linje ignorert: «{line}»"); continue; }

            var ticker = f[0].Trim().ToUpperInvariant();
            // The group is always the last column, so a name may contain commas.
            var withGroup = hasGroup && f.Length >= 3;
            var name = string.Join(",", withGroup ? f[1..^1] : f[1..]).Trim();
            var group = ScreeningGroup.Daily;
            if (withGroup && !ScreeningGroups.TryParseCode(f[^1], out group))
                warnings.Add($"{ticker}: ukjent gruppe «{f[^1].Trim()}», bruker daily");

            if (!seen.Add(ticker)) { warnings.Add($"{ticker} står flere ganger; bruker den første"); continue; }
            rows.Add(new UniverseRow(ticker, name, group));
        }
        return new Result(rows, warnings);
    }

    /// <summary>Warnings for groups that would need more provider calls in one day than the plan allows.</summary>
    public static IReadOnlyList<string> CheckQuota(IReadOnlyList<UniverseRow> rows, int dailyCallLimit, int callsPerInstrument)
    {
        if (callsPerInstrument <= 0) return [];
        return rows.GroupBy(r => r.Group).OrderBy(g => g.Key)
            .Where(g => g.Count() * callsPerInstrument > dailyCallLimit)
            .Select(g => $"Gruppen {g.Key.Code()} har {g.Count()} aksjer ({g.Count() * callsPerInstrument} kall), men grensen er {dailyCallLimit} kall per dag. " +
                         $"{g.Count() * callsPerInstrument - dailyCallLimit} kall over grensen: de siste aksjene blir ikke oppdatert.")
            .ToList();
    }
}
