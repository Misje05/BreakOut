using Breakout.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Breakout.Infrastructure.Data;

/// <summary>Strategy operations shared by the web API and the Telegram bot.</summary>
public static class StrategyCommands
{
    /// <summary>
    /// Call after a strategy's rules change: forget previous matches so the next run sends a fresh
    /// summary for the new rules instead of comparing against matches from the old ones.
    /// </summary>
    public static async Task ResetMatchStateAsync(BreakoutDbContext db, Strategy strategy, CancellationToken ct)
    {
        strategy.InitialRunCompletedAt = null;
        strategy.InitializedGroups = ScreeningGroupSet.None;
        await db.StrategyMatchStates.Where(s => s.StrategyId == strategy.Id).ExecuteDeleteAsync(ct);
    }

    /// <summary>Finds strategies by exact name, falling back to a case-insensitive partial match.</summary>
    public static async Task<List<Strategy>> FindByNameAsync(BreakoutDbContext db, string query, CancellationToken ct)
    {
        query = query.Trim();
        var all = await db.Strategies.Include(s => s.Conditions).OrderBy(s => s.Name).ToListAsync(ct);
        var exact = all.Where(s => string.Equals(s.Name, query, StringComparison.OrdinalIgnoreCase)).ToList();
        return exact.Count > 0 ? exact : all.Where(s => s.Name.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    /// <param name="group">Instrument group to fetch and screen; callers default to today's group.</param>
    /// <param name="strategyId">Run only this strategy (it must be active to be screened); null runs all active strategies.</param>
    public static ScreeningRun RequestManualRun(BreakoutDbContext db, TimeProvider clock, ScreeningGroup group, int? strategyId = null)
    {
        var run = new ScreeningRun { Trigger = ScreeningTrigger.Manual, Group = group, StrategyId = strategyId, Status = ScreeningRunStatus.Pending, RequestedAt = clock.GetUtcNow() };
        db.ScreeningRuns.Add(run);
        return run;
    }
}
