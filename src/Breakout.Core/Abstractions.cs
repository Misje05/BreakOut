using Breakout.Core.Domain;

namespace Breakout.Core;

public sealed record DailyBar(DateOnly Date, decimal Open, decimal High, decimal Low, decimal Close, long Volume);

/// <param name="DividendYieldPct">Percent, e.g. 4.2 for 4.2 %.</param>
public sealed record FundamentalData(decimal? PeRatio, decimal? MarketCap, decimal? DividendYieldPct, string? Currency);

/// <summary>Source of prices and key figures. Implementations must not throw for a single unknown ticker; return empty/null instead.</summary>
public interface IMarketDataProvider
{
    string Name { get; }
    Task<IReadOnlyList<DailyBar>> GetDailyBarsAsync(Instrument instrument, DateOnly from, CancellationToken ct);
    Task<FundamentalData?> GetFundamentalsAsync(Instrument instrument, CancellationToken ct);
}

/// <summary>Sends alert text to the user (Telegram first; other channels later).</summary>
public interface INotifier
{
    Task SendAsync(string message, CancellationToken ct);
}
