namespace Breakout.Core.Screening;

/// <summary>
/// Pure technical indicators over a series of closing prices ordered oldest → newest.
/// Every method returns null when there is not enough history, rather than a partial answer.
/// </summary>
public static class Indicators
{
    /// <summary>Simple moving average of the <paramref name="period"/> closes ending at <paramref name="endIndex"/> (inclusive).</summary>
    public static decimal? Sma(IReadOnlyList<decimal> closes, int period, int endIndex)
    {
        if (period < 1 || endIndex >= closes.Count || endIndex - period + 1 < 0) return null;
        decimal sum = 0;
        for (var i = endIndex - period + 1; i <= endIndex; i++) sum += closes[i];
        return sum / period;
    }

    public static decimal? Sma(IReadOnlyList<decimal> closes, int period) => Sma(closes, period, closes.Count - 1);

    /// <summary>Percent change from the close <paramref name="lookback"/> bars ago to the latest close.</summary>
    public static decimal? PercentChange(IReadOnlyList<decimal> closes, int lookback)
    {
        if (lookback < 1 || closes.Count <= lookback) return null;
        var start = closes[^(lookback + 1)];
        if (start == 0) return null;
        return (closes[^1] / start - 1m) * 100m;
    }

    /// <summary>Percent the latest close is below the highest close among the last <paramref name="window"/> closes (0 at a new high).</summary>
    public static decimal? DrawdownFromHigh(IReadOnlyList<decimal> closes, int window)
    {
        if (window < 1 || closes.Count < window) return null;
        var high = decimal.MinValue;
        for (var i = closes.Count - window; i < closes.Count; i++) high = Math.Max(high, closes[i]);
        if (high <= 0) return null;
        return (1m - closes[^1] / high) * 100m;
    }

    /// <summary>True if the latest close is strictly below every one of the previous <paramref name="window"/> closes.</summary>
    public static bool? IsNewLow(IReadOnlyList<decimal> closes, int window)
    {
        if (window < 1 || closes.Count < window + 1) return null;
        var last = closes[^1];
        for (var i = closes.Count - 1 - window; i < closes.Count - 1; i++)
            if (closes[i] <= last) return false;
        return true;
    }

    /// <summary>True if the latest close is strictly above every one of the previous <paramref name="window"/> closes.</summary>
    public static bool? IsNewHigh(IReadOnlyList<decimal> closes, int window)
    {
        if (window < 1 || closes.Count < window + 1) return null;
        var last = closes[^1];
        for (var i = closes.Count - 1 - window; i < closes.Count - 1; i++)
            if (closes[i] >= last) return false;
        return true;
    }

    /// <summary>
    /// Relative Strength Index using Wilder's smoothing, seeded with a simple average of the first
    /// <paramref name="period"/> changes and smoothed over the rest of the series.
    /// </summary>
    public static decimal? Rsi(IReadOnlyList<decimal> closes, int period)
    {
        if (period < 2 || closes.Count < period + 1) return null;

        decimal gain = 0, loss = 0;
        for (var i = 1; i <= period; i++)
        {
            var change = closes[i] - closes[i - 1];
            if (change > 0) gain += change; else loss -= change;
        }
        var avgGain = gain / period;
        var avgLoss = loss / period;

        for (var i = period + 1; i < closes.Count; i++)
        {
            var change = closes[i] - closes[i - 1];
            var g = change > 0 ? change : 0;
            var l = change < 0 ? -change : 0;
            avgGain = (avgGain * (period - 1) + g) / period;
            avgLoss = (avgLoss * (period - 1) + l) / period;
        }

        if (avgLoss == 0) return avgGain == 0 ? 50m : 100m;
        var rs = avgGain / avgLoss;
        return 100m - 100m / (1m + rs);
    }

    /// <summary>
    /// True if SMA(<paramref name="fast"/>) crossed from at-or-below to above SMA(<paramref name="slow"/>)
    /// (or the reverse when <paramref name="upward"/> is false) on any of the last <paramref name="withinBars"/> bars.
    /// </summary>
    public static bool? Crossed(IReadOnlyList<decimal> closes, int fast, int slow, int withinBars, bool upward)
    {
        if (withinBars < 1 || fast >= slow) return null;
        // The earliest bar checked needs a "previous" bar with a full slow SMA.
        if (closes.Count < slow + withinBars) return null;

        for (var i = closes.Count - withinBars; i < closes.Count; i++)
        {
            var prevDiff = Sma(closes, fast, i - 1)!.Value - Sma(closes, slow, i - 1)!.Value;
            var diff = Sma(closes, fast, i)!.Value - Sma(closes, slow, i)!.Value;
            if (upward ? prevDiff <= 0 && diff > 0 : prevDiff >= 0 && diff < 0) return true;
        }
        return false;
    }
}
