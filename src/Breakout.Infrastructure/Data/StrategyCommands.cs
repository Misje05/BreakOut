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

    public static ScreeningRun RequestManualRun(BreakoutDbContext db, TimeProvider clock)
    {
        var run = new ScreeningRun { Trigger = ScreeningTrigger.Manual, Status = ScreeningRunStatus.Pending, RequestedAt = clock.GetUtcNow() };
        db.ScreeningRuns.Add(run);
        return run;
    }
}
