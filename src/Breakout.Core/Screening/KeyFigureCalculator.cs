namespace Breakout.Core.Screening;

/// <summary>Key figures the user maintains by hand from company reports (changes a few times a year).</summary>
/// <param name="SharesOutstanding">Number of shares (or equity certificates).</param>
/// <param name="EpsTtm">Earnings per share, last twelve months, in <paramref name="ReportingCurrency"/>.</param>
/// <param name="DividendPerShare">Dividend per share for the last twelve months, in <paramref name="ReportingCurrency"/>.</param>
public sealed record ManualKeyFigures(
    decimal? SharesOutstanding,
    decimal? EpsTtm,
    decimal? DividendPerShare,
    string ReportingCurrency);

public sealed record ComputedKeyFigures(decimal? MarketCap, decimal? PeRatio, decimal? DividendYieldPct);

/// <summary>
/// Derives market cap, P/E and dividend yield from the latest close and manually maintained figures.
/// The share price is assumed to be in NOK (all Oslo Børs shares in the universe are quoted in NOK).
/// </summary>
public static class KeyFigureCalculator
{
    /// <param name="toNok">Units of NOK per one unit of the reporting currency (1 for NOK). Null if unknown.</param>
    public static ComputedKeyFigures Compute(decimal closeNok, ManualKeyFigures figures, decimal? toNok)
    {
        if (closeNok <= 0) return new ComputedKeyFigures(null, null, null);

        var marketCap = figures.SharesOutstanding is > 0 ? closeNok * figures.SharesOutstanding.Value : (decimal?)null;

        // P/E is not meaningful for losses or zero earnings: treat as missing, never as a low P/E.
        decimal? pe = figures.EpsTtm is > 0 && toNok is > 0
            ? Math.Round(closeNok / (figures.EpsTtm.Value * toNok.Value), 2)
            : null;

        decimal? dy = figures.DividendPerShare is >= 0 && toNok is > 0
            ? Math.Round(figures.DividendPerShare.Value * toNok.Value / closeNok * 100m, 2)
            : null;

        return new ComputedKeyFigures(marketCap, pe, dy);
    }
}
