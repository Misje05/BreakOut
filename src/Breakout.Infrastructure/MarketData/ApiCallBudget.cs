using Breakout.Core.Domain;
using Breakout.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Breakout.Infrastructure.MarketData;

/// <summary>
/// Daily request budget for providers with a hard quota (EODHD free plan: 20 calls/day).
/// Resets at UTC midnight, like EODHD's counter. The count is kept in memory and persisted in AppSettings by
/// <see cref="MarketDataUpdater"/> (see <see cref="CallUsageStore"/>), so a worker restart does not reset it.
/// The provider's own 402/429 response is the final backstop (<see cref="MarkExhausted"/>).
/// </summary>
public sealed class ApiCallBudget(int dailyLimit, TimeProvider clock)
{
    private readonly Lock _lock = new();
    private DateOnly _day;
    private int _used;

    public int DailyLimit => dailyLimit;

    public int Used
    {
        get { lock (_lock) { Roll(); return _used; } }
    }

    /// <summary>Reserves <paramref name="cost"/> calls. Returns false (and reserves nothing) if that would exceed the limit.</summary>
    public bool TryConsume(int cost = 1)
    {
        lock (_lock)
        {
            Roll();
            if (_used + cost > dailyLimit) return false;
            _used += cost;
            return true;
        }
    }

    /// <summary>The provider said the quota is used up: stop calling for the rest of the day.</summary>
    public void MarkExhausted()
    {
        lock (_lock) { Roll(); _used = dailyLimit; }
    }

    /// <summary>Today's usage, for persisting.</summary>
    public CallUsage Snapshot()
    {
        lock (_lock) { Roll(); return new CallUsage(_day, _used); }
    }

    /// <summary>Adopts a persisted count for today if it is higher than the in-memory one (e.g. after a restart).</summary>
    public void Restore(CallUsage? stored)
    {
        lock (_lock)
        {
            Roll();
            if (stored is not null && stored.Day == _day && stored.Used > _used) _used = stored.Used;
        }
    }

    /// <summary>The quota day: UTC, like EODHD's counter.</summary>
    public static DateOnly QuotaDay(TimeProvider clock) => DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);

    private void Roll()
    {
        var today = QuotaDay(clock);
        if (today == _day) return;
        _day = today;
        _used = 0;
    }
}

/// <summary>Persists provider call usage in AppSettings, so the api can show it and a restart keeps it.</summary>
public static class CallUsageStore
{
    public const string Key = "MarketData.CallsUsed";

    public static async Task<CallUsage?> LoadAsync(BreakoutDbContext db, CancellationToken ct) =>
        CallUsage.TryParse((await db.AppSettings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == Key, ct))?.Value);

    /// <summary>Stages the value; the caller's SaveChanges writes it.</summary>
    public static async Task StageAsync(BreakoutDbContext db, CallUsage usage, CancellationToken ct)
    {
        var setting = await db.AppSettings.FindAsync([Key], ct);
        if (setting is null) db.AppSettings.Add(new AppSetting { Key = Key, Value = usage.ToString() });
        else setting.Value = usage.ToString();
    }
}
