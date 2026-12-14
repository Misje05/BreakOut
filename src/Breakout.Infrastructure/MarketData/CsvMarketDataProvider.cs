using System.Globalization;
using Breakout.Core;
using Breakout.Core.Domain;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Breakout.Infrastructure.MarketData;

/// <summary>
/// Reads prices and key figures from local CSV files. Used for offline development, tests and demos,
/// or for users who bring their own data.
/// <list type="bullet">
/// <item><c>{dir}/{TICKER}.csv</c>: <c>Date,Open,High,Low,Close,Volume</c> (date as yyyy-MM-dd)</item>
/// <item><c>{dir}/fundamentals.csv</c>: <c>Ticker,PeRatio,MarketCap,DividendYieldPct,Currency</c> (empty = missing)</item>
/// </list>
/// </summary>
public sealed class CsvMarketDataProvider(IOptions<MarketDataOptions> options, ILogger<CsvMarketDataProvider> log) : IMarketDataProvider
{
    public string Name => "csv";

    private string Dir => options.Value.CsvDirectory;

    public async Task<IReadOnlyList<DailyBar>> GetDailyBarsAsync(Instrument instrument, DateOnly from, CancellationToken ct)
    {
        var path = Path.Combine(Dir, $"{instrument.Ticker}.csv");
        if (!File.Exists(path)) return [];

        var bars = new List<DailyBar>();
        foreach (var line in (await File.ReadAllLinesAsync(path, ct)).Skip(1))
        {
            var f = line.Split(',');
            if (f.Length < 6 || !DateOnly.TryParseExact(f[0], "yyyy-MM-dd", out var date) || date < from) continue;
            try
            {
                bars.Add(new DailyBar(date, Dec(f[1]), Dec(f[2]), Dec(f[3]), Dec(f[4]), long.Parse(f[5], CultureInfo.InvariantCulture)));
            }
            catch (FormatException)
            {
                log.LogWarning("Skipping malformed line in {Path}: {Line}", path, line);
            }
        }
        return bars.OrderBy(b => b.Date).ToList();
    }

    public async Task<FundamentalData?> GetFundamentalsAsync(Instrument instrument, CancellationToken ct)
    {
        var path = Path.Combine(Dir, "fundamentals.csv");
        if (!File.Exists(path)) return null;

        foreach (var line in (await File.ReadAllLinesAsync(path, ct)).Skip(1))
        {
            var f = line.Split(',');
            if (f.Length < 5 || !string.Equals(f[0], instrument.Ticker, StringComparison.OrdinalIgnoreCase)) continue;
            return new FundamentalData(NDec(f[1]), NDec(f[2]), NDec(f[3]), string.IsNullOrWhiteSpace(f[4]) ? null : f[4].Trim());
        }
        return null;
    }

    private static decimal Dec(string s) => decimal.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
    private static decimal? NDec(string s) => string.IsNullOrWhiteSpace(s) ? null : Dec(s);
}
