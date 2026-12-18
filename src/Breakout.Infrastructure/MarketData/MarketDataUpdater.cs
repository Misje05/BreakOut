using Breakout.Core;
using Breakout.Core.Domain;
using Breakout.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Breakout.Infrastructure.MarketData;

public sealed record MarketDataUpdateResult(int Instruments, int Failed, int UpToDate, int BarsWritten, int Fundamentals);

/// <summary>Fetches new bars and today's key figures for the active instruments in one screening group and stores them locally.</summary>
public sealed class MarketDataUpdater(
    BreakoutDbContext db,
    IMarketDataProvider provider,
    ApiCallBudget budget,
    IOptions<MarketDataOptions> options,
    IOptions<ScreeningOptions> screening,
    TimeProvider clock,
    ILogger<MarketDataUpdater> log)
{
    // Re-fetch a few recent days so late corrections from the provider are picked up. The fetch starts from the
    // last *stored* bar and has no end date, so a weekend stock fetched once a week (or after a skipped week)
    // still gets a gap-free history in a single call.
    internal const int OverlapDays = 5;

    private const string SourceSettingKey = "MarketData.Source";

    /// <summary>
    /// Stored prices must never mix sources (e.g. synthetic demo data with real EODHD data). When the provider
    /// changes, delete stored market data and reset match states so the next run starts clean.
    /// </summary>
    public async Task EnsureSourceAsync(CancellationToken ct)
    {
        var setting = await db.AppSettings.FindAsync([SourceSettingKey], ct);
        if (setting?.Value == provider.Name) return;

        // No record but existing prices: origin unknown, so treat it as a change too.
        if (setting is not null || await db.PriceBars.AnyAsync(ct))
        {
            log.LogWarning("Market data source changed from {Old} to {New}: deleting stored prices and key figures",
                setting?.Value ?? "unknown", provider.Name);
            await db.PriceBars.ExecuteDeleteAsync(ct);
            await db.FundamentalSnapshots.ExecuteDeleteAsync(ct);
            await db.StrategyMatchStates.ExecuteDeleteAsync(ct);
            await db.Strategies.ExecuteUpdateAsync(s => s
                .SetProperty(x => x.InitialRunCompletedAt, (DateTimeOffset?)null)
                .SetProperty(x => x.InitializedGroups, ScreeningGroupSet.None), ct);
        }
        if (setting is null) db.AppSettings.Add(new AppSetting { Key = SourceSettingKey, Value = provider.Name });
        else setting.Value = provider.Name;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Updates the instruments in <paramref name="group"/> only, so each day stays within the provider quota.</summary>
    public async Task<MarketDataUpdateResult> UpdateAsync(ScreeningGroup group, CancellationToken ct)
    {
        await EnsureSourceAsync(ct);
        // A restart must not reset today's count (EODHD free plan: 20 calls per day).
        budget.Restore(await CallUsageStore.LoadAsync(db, ct));

        var today = screening.Value.LocalToday(clock);
        var instruments = await db.Instruments.Where(i => i.IsActive && i.ScreeningGroup == group).OrderBy(i => i.Ticker).ToListAsync(ct);
        var lastDates = await db.PriceBars
            .GroupBy(b => b.InstrumentId)
            .Select(g => new { g.Key, Last = g.Max(b => b.Date) })
            .ToDictionaryAsync(x => x.Key, x => x.Last, ct);
        var hasFundamentalsToday = (await db.FundamentalSnapshots
            .Where(f => f.AsOf == today).Select(f => f.InstrumentId).ToListAsync(ct)).ToHashSet();
        var lastTradingDay = ScreeningGroups.LastTradingDay(today);

        int failed = 0, upToDate = 0, bars = 0, fundamentals = 0;
        foreach (var instrument in instruments)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var hasLast = lastDates.TryGetValue(instrument.Id, out var last);
                // Already have the latest trading day: a re-run costs no provider calls (matters on quota-limited plans).
                var barsCurrent = hasLast && last >= lastTradingDay;
                var fundamentalsCurrent = hasFundamentalsToday.Contains(instrument.Id);
                if (barsCurrent && fundamentalsCurrent)
                {
                    upToDate++;
                    continue;
                }

                IReadOnlyList<DailyBar> fetched = [];
                if (!barsCurrent)
                {
                    var from = hasLast ? last.AddDays(-OverlapDays) : today.AddDays(-options.Value.InitialHistoryDays);
                    fetched = await provider.GetDailyBarsAsync(instrument, from, ct);
                    bars += await UpsertBars(instrument.Id, fetched, ct);
                }

                FundamentalData? f = null;
                if (!fundamentalsCurrent)
                {
                    f = await provider.GetFundamentalsAsync(instrument, ct);
                    if (f is not null)
                    {
                        await UpsertFundamentals(instrument.Id, today, f, ct);
                        fundamentals++;
                    }
                }

                if (barsCurrent) upToDate++;
                else if (fetched.Count == 0) failed++;
                await CallUsageStore.StageAsync(db, budget.Snapshot(), ct);
                await db.SaveChangesAsync(ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // One bad ticker must never stop the run.
                failed++;
                log.LogWarning(ex, "Market data update failed for {Ticker}", instrument.Ticker);
                db.ChangeTracker.Clear();
            }
        }
        await CallUsageStore.StageAsync(db, budget.Snapshot(), ct);
        await db.SaveChangesAsync(ct);

        log.LogInformation("Market data ({Provider}, group {Group}): {Count} instruments, {UpToDate} already up to date, {Failed} without data, {Bars} bars, {Fund} fundamentals",
            provider.Name, group, instruments.Count, upToDate, failed, bars, fundamentals);
        return new MarketDataUpdateResult(instruments.Count, failed, upToDate, bars, fundamentals);
    }

    private async Task<int> UpsertBars(int instrumentId, IReadOnlyList<DailyBar> fetched, CancellationToken ct)
    {
        if (fetched.Count == 0) return 0;
        var minDate = fetched.Min(b => b.Date);
        var existing = await db.PriceBars
            .Where(b => b.InstrumentId == instrumentId && b.Date >= minDate)
            .ToDictionaryAsync(b => b.Date, ct);

        foreach (var b in fetched)
        {
            if (!existing.TryGetValue(b.Date, out var bar))
            {
                bar = new PriceBar { InstrumentId = instrumentId, Date = b.Date };
                db.PriceBars.Add(bar);
            }
            bar.Open = b.Open; bar.High = b.High; bar.Low = b.Low; bar.Close = b.Close; bar.Volume = b.Volume;
        }
        return fetched.Count;
    }

    private async Task UpsertFundamentals(int instrumentId, DateOnly today, FundamentalData f, CancellationToken ct)
    {
        var snap = await db.FundamentalSnapshots.FindAsync([instrumentId, today], ct);
        if (snap is null)
        {
            snap = new FundamentalSnapshot { InstrumentId = instrumentId, AsOf = today };
            db.FundamentalSnapshots.Add(snap);
        }
        snap.PeRatio = f.PeRatio;
        snap.MarketCap = f.MarketCap;
        snap.DividendYieldPct = f.DividendYieldPct;
        snap.Currency = f.Currency;
    }
}
