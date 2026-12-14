using Breakout.Core.Screening;

namespace Breakout.Core.Tests;

public class KeyFigureCalculatorTests
{
    [Fact]
    public void Nok_company()
    {
        var r = KeyFigureCalculator.Compute(200m, new ManualKeyFigures(1_000_000_000m, 20m, 10m, "NOK"), 1m);
        Assert.Equal(200_000_000_000m, r.MarketCap);
        Assert.Equal(10m, r.PeRatio);
        Assert.Equal(5m, r.DividendYieldPct);
    }

    [Fact]
    public void Usd_reporting_company_converts_eps_and_dividend()
    {
        // EPS 2 USD at 10 NOK/USD = 20 NOK; price 300 NOK → P/E 15. Dividend 1.5 USD = 15 NOK → 5 %.
        var r = KeyFigureCalculator.Compute(300m, new ManualKeyFigures(100m, 2m, 1.5m, "USD"), 10m);
        Assert.Equal(15m, r.PeRatio);
        Assert.Equal(5m, r.DividendYieldPct);
        Assert.Equal(30_000m, r.MarketCap); // market cap uses the NOK price, no conversion
    }

    [Fact]
    public void Loss_or_unknown_currency_gives_missing_pe()
    {
        Assert.Null(KeyFigureCalculator.Compute(100m, new ManualKeyFigures(1m, -3m, null, "NOK"), 1m).PeRatio);
        Assert.Null(KeyFigureCalculator.Compute(100m, new ManualKeyFigures(1m, 5m, null, "USD"), null).PeRatio);
    }

    [Fact]
    public void Missing_fields_stay_missing()
    {
        var r = KeyFigureCalculator.Compute(100m, new ManualKeyFigures(null, null, null, "NOK"), 1m);
        Assert.Null(r.MarketCap);
        Assert.Null(r.PeRatio);
        Assert.Null(r.DividendYieldPct);
    }
}
