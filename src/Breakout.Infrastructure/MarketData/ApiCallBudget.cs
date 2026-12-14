namespace Breakout.Infrastructure.MarketData;

/// <summary>
/// Daily request budget for providers with a hard quota (EODHD free plan: 20 calls/day).
/// Resets at UTC midnight, like EODHD's counter. In-memory: a worker restart resets the count,
/// in which case the provider's own 402/429 response is the backstop (<see cref="MarkExhausted"/>).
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

    private void Roll()
    {
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        if (today == _day) return;
        _day = today;
        _used = 0;
    }
}
