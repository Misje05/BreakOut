using System.Globalization;
using Breakout.Core.Domain;
using Breakout.Core.Screening;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Breakout.Infrastructure.MarketData;

/// <summary>
/// Reads manually maintained key figures and FX rates from CSV files, re-read on every screening run so
/// edits take effect without a restart.
/// <list type="bullet">
/// <item><c>key-figures.csv</c>: <c>ticker,shares,eps_ttm,dividend_per_share,currency,source</c> (empty = unknown)</item>
/// <item><c>fx-rates.csv</c>: <c>currency,nok</c>, e.g. <c>USD,10.5</c> (NOK is always 1)</item>
/// </list>
/// </summary>
public sealed class KeyFiguresFile(IOptions<MarketDataOptions> options, ILogger<KeyFiguresFile> log)
{
    public sealed record Loaded(IReadOnlyDictionary<string, ManualKeyFigures> Figures, IReadOnlyDictionary<string, decimal> FxToNok)
    {
        public static readonly Loaded Empty = new(new Dictionary<string, ManualKeyFigures>(), new Dictionary<string, decimal> { ["NOK"] = 1m });

        /// <summary>Computes a snapshot from the latest close, or null if the ticker has no manual figures.</summary>
        public FundamentalSnapshot? Compute(Instrument instrument, decimal lastClose, DateOnly asOf)
        {
            if (!Figures.TryGetValue(instrument.Ticker, out var f)) return null;
            var rate = FxToNok.TryGetValue(f.ReportingCurrency, out var r) ? r : (decimal?)null;
            var c = KeyFigureCalculator.Compute(lastClose, f, rate);
            return new FundamentalSnapshot
            {
                InstrumentId = instrument.Id,
                AsOf = asOf,
                MarketCap = c.MarketCap,
                PeRatio = c.PeRatio,
                DividendYieldPct = c.DividendYieldPct,
                Currency = "NOK",
            };
        }
    }

    public async Task<Loaded> LoadAsync(CancellationToken ct)
    {
        var fx = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase) { ["NOK"] = 1m };
        foreach (var f in await ReadRows(options.Value.FxRatesFile, 2, ct))
        {
            var rate = TryDec(f[1]);
            if (rate is > 0) fx[f[0].Trim().ToUpperInvariant()] = rate.Value;
        }

        var figures = new Dictionary<string, ManualKeyFigures>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in await ReadRows(options.Value.KeyFiguresFile, 5, ct))
        {
            var currency = string.IsNullOrWhiteSpace(f[4]) ? "NOK" : f[4].Trim().ToUpperInvariant();
            if (!fx.ContainsKey(currency))
                log.LogWarning("Key figures for {Ticker} are in {Currency}, but fx-rates.csv has no rate for it; P/E and dividend yield will be missing",
                    f[0].Trim(), currency);
            figures[f[0].Trim().ToUpperInvariant()] = new ManualKeyFigures(TryDec(f[1]), TryDec(f[2]), TryDec(f[3]), currency);
        }
        return new Loaded(figures, fx);
    }

    private async Task<List<string[]>> ReadRows(string path, int minFields, CancellationToken ct)
    {
        if (!File.Exists(path)) return [];
        return (await File.ReadAllLinesAsync(path, ct))
            .Skip(1)
            .Select(l => l.Trim())
            .Where(l => l.Length > 0 && !l.StartsWith('#'))
            .Select(l => l.Split(','))
            .Where(f => f.Length >= minFields && f[0].Trim().Length > 0)
            .ToList();
    }

    private static decimal? TryDec(string s) =>
        decimal.TryParse(s.Trim().Replace("_", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;
}
