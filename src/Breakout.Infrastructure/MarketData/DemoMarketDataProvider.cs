using Breakout.Core;
using Breakout.Core.Domain;

namespace Breakout.Infrastructure.MarketData;

/// <summary>
/// SYNTHETIC data for trying Breakout without any external source. Each ticker gets a deterministic random
/// walk anchored at a fixed start date (the same date always gives the same price), continuing up to today,
/// plus made-up key figures. Never use for real decisions.
/// </summary>
public sealed class DemoMarketDataProvider(TimeProvider clock) : IMarketDataProvider
{
    private static readonly DateOnly SeriesStart = new(2023, 1, 2);

    public string Name => "demo";

    public Task<IReadOnlyList<DailyBar>> GetDailyBarsAsync(Instrument instrument, DateOnly from, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var bars = Generate(instrument.Ticker, today).Where(b => b.Date >= from).ToList();
        return Task.FromResult<IReadOnlyList<DailyBar>>(bars);
    }

    public Task<FundamentalData?> GetFundamentalsAsync(Instrument instrument, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var last = Generate(instrument.Ticker, today).LastOrDefault();
        if (last is null) return Task.FromResult<FundamentalData?>(null);

        var rng = new Random(Seed(instrument.Ticker) ^ 0x5eed);
        var shares = (decimal)(rng.NextDouble() * 2.4 + 0.05) * 1_000_000_000m;        // 50 M – 2.45 B shares
        var peDraw = Math.Round((decimal)(rng.NextDouble() * 26 + 4), 2);                // P/E 4–30
        var pe = rng.NextDouble() < 0.1 ? (decimal?)null : peDraw;                       // ~10 % loss-making
        var dy = Math.Round((decimal)(rng.NextDouble() * 9), 2);
        return Task.FromResult<FundamentalData?>(new FundamentalData(pe, Math.Round(last.Close * shares, 0), dy, "NOK"));
    }

    private static IEnumerable<DailyBar> Generate(string ticker, DateOnly until)
    {
        var rng = new Random(Seed(ticker));
        var price = rng.NextDouble() * 450 + 50;
        var sigma = rng.NextDouble() * 0.013 + 0.012;     // 1.2–2.5 % daily volatility
        var drift = rng.NextDouble() * 0.0014 - 0.0006;

        for (var d = SeriesStart; d <= until; d = d.AddDays(1))
        {
            if (d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) continue;
            // Box–Muller for a normal draw.
            var z = Math.Sqrt(-2 * Math.Log(1 - rng.NextDouble())) * Math.Cos(2 * Math.PI * rng.NextDouble());
            var open = price * (1 + (rng.NextDouble() - 0.5) * 0.006);
            price *= Math.Exp(drift + sigma * z);
            var high = Math.Max(open, price) * (1 + rng.NextDouble() * 0.01);
            var low = Math.Min(open, price) * (1 - rng.NextDouble() * 0.01);
            var volume = (long)(rng.NextDouble() * 4_000_000 + 50_000);
            yield return new DailyBar(d, R(open), R(high), R(low), R(price), volume);
        }
    }

    private static decimal R(double v) => Math.Round((decimal)v, 2);

    /// <summary>Stable across processes and .NET versions (unlike string.GetHashCode).</summary>
    private static int Seed(string ticker)
    {
        unchecked
        {
            var h = (int)2166136261;
            foreach (var ch in ticker) h = (h ^ ch) * 16777619;
            return h & int.MaxValue;
        }
    }
}
