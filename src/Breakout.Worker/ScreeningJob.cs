using System.Text;
using Breakout.Core;
using Breakout.Core.Domain;
using Breakout.Core.Screening;
using Breakout.Infrastructure;
using Breakout.Infrastructure.Data;
using Breakout.Infrastructure.MarketData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Breakout.Worker;

public sealed record ScreeningSummary(int Strategies, int Instruments, int NewSignals, int Skipped, string MarketData)
{
    public override string ToString() =>
        $"{Strategies} strategier × {Instruments} aksjer, {NewSignals} nye signaler, {Skipped} hoppet over pga. manglende data. {MarketData}";
}

/// <summary>One screening run: refresh data → evaluate every active strategy → record transitions → alert.</summary>
public sealed class ScreeningJob(
    BreakoutDbContext db,
    MarketDataUpdater updater,
    KeyFiguresFile keyFigures,
    INotifier notifier,
    IOptions<ScreeningOptions> options,
    TimeProvider clock,
    ILogger<ScreeningJob> log)
{
    // Enough for 52-week checks, SMA200 + cross window and a well-converged RSI.
    private const int BarsToLoad = 400;
    private const int MaxSummaryLines = 40;

    public async Task<ScreeningSummary> RunAsync(CancellationToken ct)
    {
        var md = await updater.UpdateAsync(ct);
        var mdText = $"Kursdata: {md.Instruments - md.Failed}/{md.Instruments} oppdatert.";

        var now = clock.GetUtcNow();
        var tz = options.Value.ParsedTimeZone;
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, tz).DateTime);
        var oldestAcceptedBar = today.AddDays(-options.Value.MaxBarAgeDays);

        var strategies = await db.Strategies.Include(s => s.Conditions)
            .Where(s => s.IsActive).OrderBy(s => s.Name).ToListAsync(ct);
        var instruments = await db.Instruments.Where(i => i.IsActive).OrderBy(i => i.Ticker).ToListAsync(ct);
        if (strategies.Count == 0 || instruments.Count == 0)
            return new ScreeningSummary(strategies.Count, instruments.Count, 0, 0, mdText);

        var data = await LoadData(instruments, oldestAcceptedBar, ct);

        var alerts = new List<(string Text, List<Signal> Signals)>();
        int newSignals = 0, skipped = 0;
        foreach (var strategy in strategies)
        {
            var states = await db.StrategyMatchStates.Where(s => s.StrategyId == strategy.Id)
                .ToDictionaryAsync(s => s.InstrumentId, ct);
            var isInitial = strategy.InitialRunCompletedAt is null;
            var currentMatches = new List<string>();
            var evaluated = 0;
            var newMatches = new List<(Signal Signal, string Line)>();

            foreach (var instrument in instruments)
            {
                var (closes, lastDate, fundamentals) = data[instrument.Id];
                // Stale or missing prices count as missing data: never a match, and previous state is kept.
                var input = new InstrumentData(lastDate is null ? [] : closes, fundamentals);
                var result = StrategyEvaluator.Evaluate(strategy.Conditions, input);

                states.TryGetValue(instrument.Id, out var state);
                var outcome = TransitionDetector.Detect(state?.IsMatching, result);
                if (outcome == TransitionOutcome.Skipped) { skipped++; continue; }
                evaluated++;

                if (state is null)
                {
                    state = new StrategyMatchState { StrategyId = strategy.Id, InstrumentId = instrument.Id, LastChangedAt = now };
                    db.StrategyMatchStates.Add(state);
                }
                if (state.IsMatching != result.Matched) state.LastChangedAt = now;
                state.IsMatching = result.Matched;
                state.LastEvaluatedAt = now;

                if (result.Matched) currentMatches.Add(SignalFormatter.FormatMatch(instrument, result));

                if (outcome == TransitionOutcome.NewMatch && !isInitial)
                {
                    var line = SignalFormatter.FormatMatch(instrument, result);
                    var signal = new Signal
                    {
                        StrategyId = strategy.Id,
                        InstrumentId = instrument.Id,
                        TriggeredAt = now,
                        // Fundamental-only strategies can match without fresh prices.
                        TradingDate = lastDate ?? today,
                        Message = $"{strategy.Name}: {line}",
                    };
                    db.Signals.Add(signal);
                    newMatches.Add((signal, line));
                }
            }

            if (isInitial && evaluated == 0)
            {
                // No usable data for any stock yet: a "nothing matches" summary would be misleading. Try next run.
                log.LogWarning("Strategy {Name}: no stock had complete data; initial summary postponed", strategy.Name);
            }
            else if (isInitial)
            {
                strategy.InitialRunCompletedAt = now;
                alerts.Add((FormatInitialSummary(strategy, currentMatches), []));
            }
            else if (newMatches.Count == 1)
            {
                alerts.Add(($"🚀 {strategy.Name}: {newMatches[0].Line}", [newMatches[0].Signal]));
            }
            else if (newMatches.Count > 1)
            {
                alerts.Add((FormatList($"🚀 {strategy.Name}: {newMatches.Count} nye treff", newMatches.Select(m => m.Line).ToList()),
                    newMatches.Select(m => m.Signal).ToList()));
            }
            newSignals += newMatches.Count;
        }

        // Persist state before notifying: a failed message must not cause a repeat alert on the next run.
        await db.SaveChangesAsync(ct);

        foreach (var (text, signals) in alerts)
        {
            try
            {
                await notifier.SendAsync(text, ct);
                foreach (var s in signals) s.NotifiedAt = clock.GetUtcNow();
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Signals stay stored (visible in the web app and /signaler) even if delivery fails.
                log.LogError(ex, "Sending alert failed");
            }
        }
        await db.SaveChangesAsync(ct);

        return new ScreeningSummary(strategies.Count, instruments.Count, newSignals, skipped, mdText);
    }

    private async Task<Dictionary<int, (IReadOnlyList<decimal> Closes, DateOnly? LastDate, FundamentalSnapshot? Fundamentals)>> LoadData(
        List<Instrument> instruments, DateOnly oldestAcceptedBar, CancellationToken ct)
    {
        var result = new Dictionary<int, (IReadOnlyList<decimal>, DateOnly?, FundamentalSnapshot?)>();
        var manual = await keyFigures.LoadAsync(ct);
        foreach (var instrument in instruments)
        {
            var bars = await db.PriceBars.AsNoTracking()
                .Where(b => b.InstrumentId == instrument.Id)
                .OrderByDescending(b => b.Date)
                .Take(BarsToLoad)
                .Select(b => new { b.Date, b.Close })
                .ToListAsync(ct);
            bars.Reverse();

            var fundamentals = await db.FundamentalSnapshots.AsNoTracking()
                .Where(f => f.InstrumentId == instrument.Id && f.AsOf >= oldestAcceptedBar)
                .OrderByDescending(f => f.AsOf)
                .FirstOrDefaultAsync(ct);

            var last = bars.Count > 0 ? bars[^1].Date : (DateOnly?)null;
            if (last < oldestAcceptedBar) last = null;
            // Provider fundamentals (paid plans) win; otherwise derive them from the user's own key figures
            // and the latest close. Never from a stale price.
            if (fundamentals is null && last is not null)
                fundamentals = manual.Compute(instrument, bars[^1].Close, last.Value);
            result[instrument.Id] = (bars.Select(b => b.Close).ToList(), last, fundamentals);
        }
        return result;
    }

    private static string FormatInitialSummary(Strategy strategy, List<string> matches)
    {
        var header = $"📋 {strategy.Name} er aktiv ({SignalFormatter.DescribeStrategy(strategy)}).\n" +
                     (matches.Count == 0
                         ? "Ingen aksjer matcher nå. Du får varsel når en aksje begynner å matche."
                         : $"Matcher nå: {matches.Count}. Fremover varsles bare nye treff.");
        return matches.Count == 0 ? header : FormatList(header, matches);
    }

    private static string FormatList(string header, List<string> lines)
    {
        var sb = new StringBuilder(header);
        foreach (var line in lines.Take(MaxSummaryLines)) sb.Append("\n• ").Append(line);
        if (lines.Count > MaxSummaryLines) sb.Append($"\n… og {lines.Count - MaxSummaryLines} til (se webappen).");
        return sb.ToString();
    }
}
