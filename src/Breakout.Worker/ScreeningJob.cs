using System.Text;
using Breakout.Core;
using Breakout.Core.Domain;
using Breakout.Core.Screening;
using Breakout.Infrastructure;
using Breakout.Infrastructure.Data;
using Breakout.Infrastructure.MarketData;
using Breakout.Infrastructure.Screening;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Breakout.Worker;

public sealed record ScreeningSummary(ScreeningGroup Group, int Strategies, int Instruments, int NewSignals, int Skipped, string MarketData, string? OnlyStrategy = null)
{
    public override string ToString() =>
        $"{Group.Label()}: " + (OnlyStrategy is null ? "" : $"bare {OnlyStrategy}, ") +
        $"{Strategies} strategier × {Instruments} aksjer, {NewSignals} nye signaler, {Skipped} hoppet over pga. manglende data. {MarketData}";
}

/// <summary>
/// One screening run for one instrument group: refresh that group's data → evaluate active strategies on the group →
/// record transitions → alert. Instruments in other groups are not touched, so their week-old prices can never
/// produce a signal or change match state on the wrong day.
/// </summary>
public sealed class ScreeningJob(
    BreakoutDbContext db,
    MarketDataUpdater updater,
    ScreeningDataLoader loader,
    INotifier notifier,
    TimeProvider clock,
    ILogger<ScreeningJob> log)
{
    private const int MaxSummaryLines = 40;

    /// <param name="strategyId">Screen only this strategy (if it is active); null screens all active strategies.</param>
    /// <param name="group">The instrument group to fetch and screen.</param>
    public async Task<ScreeningSummary> RunAsync(int? strategyId, ScreeningGroup group, CancellationToken ct)
    {
        var md = await updater.UpdateAsync(group, ct);
        var mdText = $"Kursdata: {md.Instruments - md.Failed}/{md.Instruments} oppdatert.";

        var now = clock.GetUtcNow();
        var today = loader.Today();

        var strategies = await db.Strategies.Include(s => s.Conditions)
            .Where(s => s.IsActive && (strategyId == null || s.Id == strategyId)).OrderBy(s => s.Name).ToListAsync(ct);
        var only = strategyId is null
            ? null
            : await db.Strategies.Where(s => s.Id == strategyId).Select(s => s.Name).FirstOrDefaultAsync(ct) ?? $"strategi {strategyId}";
        // Only this group: other groups keep their state until their own day.
        var instruments = (await db.Instruments.OrderBy(i => i.Ticker).ToListAsync(ct)).InGroup(group).ToList();
        if (strategies.Count == 0 || instruments.Count == 0)
            return new ScreeningSummary(group, strategies.Count, instruments.Count, 0, 0, mdText, only);

        var data = await loader.LoadAsync(instruments, today, ct);

        var alerts = new List<(string Text, List<Signal> Signals)>();
        int newSignals = 0, skipped = 0;
        foreach (var strategy in strategies)
        {
            var states = await db.StrategyMatchStates.Where(s => s.StrategyId == strategy.Id)
                .ToDictionaryAsync(s => s.InstrumentId, ct);
            // First run for this group (each group gets its own overview; see ScreeningGroups.NeedsInitialRun).
            var isInitial = strategy.NeedsInitialRun(group);
            var currentMatches = new List<string>();
            var evaluated = 0;
            var newMatches = new List<(Signal Signal, string Line)>();
            var initialSignals = new List<Signal>();
            var conditions = strategy.Conditions.OrderBy(c => c.Position).ToList();

            foreach (var instrument in instruments)
            {
                var input = data[instrument.Id];
                var lastDate = input.LastDate;
                // Stale or missing prices count as missing data: never a match, and previous state is kept.
                var result = StrategyEvaluator.Evaluate(conditions, input.ToEvaluatorInput());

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

                if (result.Matched)
                {
                    var line = SignalFormatter.FormatMatch(instrument, result);
                    currentMatches.Add(line);
                    if (isInitial)
                    {
                        // Stored so /signaler and the web app show the first overview; flagged so statistics can skip it.
                        var signal = NewSignal(strategy, instrument, line, lastDate ?? today, now);
                        signal.IsInitial = true;
                        db.Signals.Add(signal);
                        initialSignals.Add(signal);
                    }
                }

                if (outcome == TransitionOutcome.NewMatch && !isInitial)
                {
                    var line = SignalFormatter.FormatMatch(instrument, result);
                    // Fundamental-only strategies can match without fresh prices.
                    var signal = NewSignal(strategy, instrument, line, lastDate ?? today, now);
                    db.Signals.Add(signal);
                    newMatches.Add((signal, line));
                }
            }

            if (isInitial && evaluated == 0)
            {
                // No usable data for any stock yet: a "nothing matches" summary would be misleading. Try next run.
                log.LogWarning("Strategy {Name}: no stock in group {Group} had complete data; initial summary postponed", strategy.Name, group);
            }
            else if (isInitial)
            {
                strategy.MarkInitialized(group, now);
                alerts.Add((FormatInitialSummary(strategy, group, currentMatches), initialSignals));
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

        return new ScreeningSummary(group, strategies.Count, instruments.Count, newSignals, skipped, mdText, only);
    }

    private static Signal NewSignal(Strategy strategy, Instrument instrument, string line, DateOnly tradingDate, DateTimeOffset now) => new()
    {
        StrategyId = strategy.Id,
        InstrumentId = instrument.Id,
        TriggeredAt = now,
        TradingDate = tradingDate,
        Message = $"{strategy.Name}: {line}",
    };

    private static string FormatInitialSummary(Strategy strategy, ScreeningGroup group, List<string> matches)
    {
        var header = (group == ScreeningGroup.Daily
                         ? $"📋 {strategy.Name} er aktiv ({SignalFormatter.DescribeStrategy(strategy)}).\n"
                         : $"📋 {strategy.Name}: første oversikt for {group.GroupName()} ({SignalFormatter.DescribeStrategy(strategy)}).\n") +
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
