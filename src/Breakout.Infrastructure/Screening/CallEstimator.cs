using Breakout.Core.Domain;
using Breakout.Infrastructure.Data;
using Breakout.Infrastructure.MarketData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Breakout.Infrastructure.Screening;

/// <summary>Today's screening group and what running a group would cost in provider calls (for manual runs).</summary>
public sealed class CallEstimator(
    BreakoutDbContext db,
    IOptions<MarketDataOptions> marketData,
    IOptions<ScreeningOptions> screening,
    TimeProvider clock)
{
    public ScreeningGroup TodayGroup() => ScreeningGroups.ForDate(screening.Value.LocalToday(clock));

    public async Task<CallEstimate> EstimateAsync(ScreeningGroup group, CancellationToken ct)
    {
        var lastTradingDay = ScreeningGroups.LastTradingDay(screening.Value.LocalToday(clock));
        var ids = await db.Instruments.Where(i => i.IsActive && i.ScreeningGroup == group).Select(i => i.Id).ToListAsync(ct);
        // Same rule as MarketDataUpdater: an instrument that already has the latest trading day costs nothing.
        var current = await db.PriceBars.Where(b => ids.Contains(b.InstrumentId))
            .GroupBy(b => b.InstrumentId)
            .CountAsync(g => g.Max(b => b.Date) >= lastTradingDay, ct);
        var used = CallUsage.UsedOn(
            (await db.AppSettings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == CallUsageStore.Key, ct))?.Value,
            ApiCallBudget.QuotaDay(clock));

        return new CallEstimate(group, ids.Count, ids.Count - current, marketData.Value.CallsPerInstrument, used,
            marketData.Value.DailyCallLimit);
    }
}
