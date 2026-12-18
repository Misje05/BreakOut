using Breakout.Core.Domain;
using Breakout.Core.Screening;
using Breakout.Infrastructure.Data;
using Breakout.Infrastructure.MarketData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Breakout.Infrastructure.Screening;

/// <param name="LastDate">Date of the newest bar, or null if there is none or it is too old to trust.</param>
public sealed record InstrumentInput(IReadOnlyList<decimal> Closes, DateOnly? LastDate, FundamentalSnapshot? Fundamentals)
{
    /// <summary>Stale or missing prices count as missing data, so they can never produce a match.</summary>
    public InstrumentData ToEvaluatorInput() => new(LastDate is null ? [] : Closes, Fundamentals);
}

/// <summary>
/// Loads what the rule engine needs from the database (stored prices and fundamentals) plus the user's own key
/// figures. Never calls a market data provider, so it is safe to use for on-demand views.
/// </summary>
public sealed class ScreeningDataLoader(
    BreakoutDbContext db,
    KeyFiguresFile keyFigures,
    IOptions<ScreeningOptions> options,
    TimeProvider clock)
{
    /// <summary>Enough for 52-week checks, SMA200 + cross window and a well-converged RSI.</summary>
    public const int BarsToLoad = 400;

    /// <summary>Today's date in the screening time zone.</summary>
    public DateOnly Today() => options.Value.LocalToday(clock);

    /// <summary>A timestamp as a local date in the screening time zone.</summary>
    public DateOnly LocalDate(DateTimeOffset at) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, options.Value.ParsedTimeZone).DateTime);

    /// <param name="forDisplay">
    /// False for screening: bars older than MaxBarAgeDays count as missing, so stale prices never produce a signal.
    /// True for views (/matcher, web app): weekend-group stocks, updated once a week, may be one week older.
    /// </param>
    public async Task<Dictionary<int, InstrumentInput>> LoadAsync(IReadOnlyCollection<Instrument> instruments, DateOnly today,
        CancellationToken ct, bool forDisplay = false)
    {
        var result = new Dictionary<int, InstrumentInput>();
        var manual = await keyFigures.LoadAsync(ct);
        foreach (var instrument in instruments)
        {
            var oldestAcceptedBar = today.AddDays(-ScreeningGroups.MaxBarAgeDays(instrument.ScreeningGroup, options.Value.MaxBarAgeDays, forDisplay));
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
            result[instrument.Id] = new InstrumentInput(bars.Select(b => b.Close).ToList(), last, fundamentals);
        }
        return result;
    }
}
