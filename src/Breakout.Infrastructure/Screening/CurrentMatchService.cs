using Breakout.Core.Domain;
using Breakout.Core.Screening;
using Breakout.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Breakout.Infrastructure.Screening;

/// <param name="HasRun">False until the strategy's first screening run for its current rules.</param>
public sealed record StrategyMatches(Strategy Strategy, bool HasRun, IReadOnlyList<CurrentMatch> Matches)
{
    public string Format() => MatchListFormatter.Format(Strategy.Name, Strategy.IsActive, HasRun, Matches);
}

/// <summary>
/// Which stocks match a strategy right now. The match set comes from the last screening run
/// (<see cref="StrategyMatchState"/>); the numbers shown are recomputed from stored data, never fetched.
/// </summary>
public sealed class CurrentMatchService(BreakoutDbContext db, ScreeningDataLoader loader)
{
    public async Task<StrategyMatches?> GetAsync(int strategyId, CancellationToken ct)
    {
        var strategy = await db.Strategies.AsNoTracking().Include(s => s.Conditions)
            .FirstOrDefaultAsync(s => s.Id == strategyId, ct);
        return strategy is null ? null : (await GetAsync([strategy], ct))[0];
    }

    public async Task<IReadOnlyList<StrategyMatches>> GetActiveAsync(CancellationToken ct)
    {
        var strategies = await db.Strategies.AsNoTracking().Include(s => s.Conditions)
            .Where(s => s.IsActive).OrderBy(s => s.Name).ToListAsync(ct);
        return await GetAsync(strategies, ct);
    }

    private async Task<IReadOnlyList<StrategyMatches>> GetAsync(IReadOnlyList<Strategy> strategies, CancellationToken ct)
    {
        var ids = strategies.Select(s => s.Id).ToList();
        var states = await (
                from m in db.StrategyMatchStates.AsNoTracking()
                join i in db.Instruments.AsNoTracking() on m.InstrumentId equals i.Id
                where m.IsMatching && i.IsActive && ids.Contains(m.StrategyId)
                select new { m.StrategyId, m.LastChangedAt, Instrument = i })
            .ToListAsync(ct);

        var instruments = states.Select(s => s.Instrument).DistinctBy(i => i.Id).ToList();
        var data = await loader.LoadAsync(instruments, loader.Today(), ct, forDisplay: true);

        return strategies.Select(strategy =>
        {
            var conditions = strategy.Conditions.OrderBy(c => c.Position).ToList();
            var matches = states.Where(s => s.StrategyId == strategy.Id)
                .Select(s => new CurrentMatch(
                    s.Instrument,
                    StrategyEvaluator.Evaluate(conditions, data[s.Instrument.Id].ToEvaluatorInput()),
                    loader.LocalDate(s.LastChangedAt),
                    data[s.Instrument.Id].LastDate))
                .ToList();
            return new StrategyMatches(strategy, strategy.InitialRunCompletedAt is not null, matches);
        }).ToList();
    }
}
