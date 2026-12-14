using Breakout.Core.Screening;

namespace Breakout.Core.Tests;

public class IndicatorsTests
{
    private static decimal[] Range(int from, int count) => Enumerable.Range(from, count).Select(i => (decimal)i).ToArray();

    [Fact]
    public void Sma_averages_last_period_values()
    {
        Assert.Equal(4m, Indicators.Sma([1, 2, 3, 4, 5], 3)); // (3+4+5)/3
        Assert.Null(Indicators.Sma([1, 2], 3));
    }

    [Fact]
    public void PercentChange_uses_close_lookback_bars_ago()
    {
        Assert.Equal(-50m, Indicators.PercentChange([200, 150, 100], 2));
        Assert.Equal(50m, Indicators.PercentChange([200, 100, 150], 1));
        Assert.Null(Indicators.PercentChange([1, 2], 2));
    }

    [Fact]
    public void DrawdownFromHigh_measures_distance_below_window_high()
    {
        Assert.Equal(30m, Indicators.DrawdownFromHigh([50, 100, 80, 70], 3));
        // The 200 is outside the window of 3.
        Assert.Equal(0m, Indicators.DrawdownFromHigh([200, 60, 80, 90], 3));
        Assert.Null(Indicators.DrawdownFromHigh([1, 2], 3));
    }

    [Fact]
    public void NewLow_and_NewHigh_are_strict_and_need_full_window()
    {
        Assert.True(Indicators.IsNewLow([5, 4, 3, 2], 3));
        Assert.False(Indicators.IsNewLow([5, 2, 3, 2], 3)); // equal is not a new low
        Assert.Null(Indicators.IsNewLow([5, 4, 3], 3));
        Assert.True(Indicators.IsNewHigh([1, 2, 3, 4], 3));
        Assert.False(Indicators.IsNewHigh([1, 4, 3, 4], 3));
    }

    [Fact]
    public void Rsi_matches_wilder_reference_example()
    {
        // Classic Wilder example series. Hand-computed: avg gain 3.34/14, avg loss 1.40/14 → RSI 70.46;
        // next bar (−0.28) → 66.25.
        decimal[] closes =
        [
            44.34m, 44.09m, 44.15m, 43.61m, 44.33m, 44.83m, 45.10m, 45.42m, 45.84m, 46.08m,
            45.89m, 46.03m, 45.61m, 46.28m, 46.28m, 46.00m,
        ];
        Assert.Equal(70.46m, Math.Round(Indicators.Rsi(closes[..15], 14)!.Value, 2));
        Assert.Equal(66.25m, Math.Round(Indicators.Rsi(closes, 14)!.Value, 2));
    }

    [Fact]
    public void Rsi_edge_cases()
    {
        Assert.Equal(100m, Indicators.Rsi(Range(1, 20), 14));
        Assert.Equal(50m, Indicators.Rsi(Enumerable.Repeat(10m, 20).ToArray(), 14));
        Assert.Null(Indicators.Rsi(Range(1, 14), 14));
    }

    [Fact]
    public void Crossed_detects_golden_cross_within_window()
    {
        // 200 falling bars then a sharp rally: SMA50 eventually crosses above SMA200.
        var closes = new List<decimal>();
        for (var i = 0; i < 250; i++) closes.Add(200 - i * 0.5m);
        var crossedAt = -1;
        for (var i = 0; i < 200 && crossedAt < 0; i++)
        {
            closes.Add(closes[^1] + 3m);
            if (Indicators.Crossed(closes, 50, 200, 1, upward: true) == true) crossedAt = closes.Count - 1;
        }
        Assert.True(crossedAt > 0);

        var atCross = closes.Take(crossedAt + 1).ToList();
        Assert.True(Indicators.Crossed(atCross, 50, 200, 5, upward: true));
        Assert.False(Indicators.Crossed(atCross, 50, 200, 5, upward: false));

        // Ten more rising bars: the cross is now outside a 5-bar window.
        var later = atCross.ToList();
        for (var i = 0; i < 10; i++) later.Add(later[^1] + 3m);
        Assert.False(Indicators.Crossed(later, 50, 200, 5, upward: true));
    }

    [Fact]
    public void Crossed_needs_enough_history()
    {
        Assert.Null(Indicators.Crossed(Range(1, 204), 50, 200, 5, upward: true));
        Assert.NotNull(Indicators.Crossed(Range(1, 205), 50, 200, 5, upward: true));
    }
}
