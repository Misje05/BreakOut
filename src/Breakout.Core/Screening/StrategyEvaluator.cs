using Breakout.Core.Domain;

namespace Breakout.Core.Screening;

/// <summary>Market data for one instrument: closing prices oldest → newest, plus the latest fundamentals.</summary>
public sealed record InstrumentData(IReadOnlyList<decimal> Closes, FundamentalSnapshot? Fundamentals);

/// <param name="ActualValue">
/// The instrument's actual value for the condition (e.g. P/E 7.2), in the same unit as the threshold.
/// Null for boolean conditions and when data is missing.
/// </param>
/// <param name="MissingReason">Set when the condition could not be evaluated. Missing data never matches.</param>
public sealed record ConditionResult(Condition Condition, bool Matched, decimal? ActualValue, string? MissingReason)
{
    public bool IsMissingData => MissingReason is not null;
}

public sealed record EvaluationResult(bool Matched, IReadOnlyList<ConditionResult> Conditions)
{
    public bool HasMissingData => Conditions.Any(c => c.IsMissingData);
}

/// <summary>
/// Deterministic rule evaluation. A strategy matches only when it has at least one condition and
/// every condition is evaluable and satisfied.
/// </summary>
public static class StrategyEvaluator
{
    private const decimal Billion = 1_000_000_000m;

    public static EvaluationResult Evaluate(IReadOnlyList<Condition> conditions, InstrumentData data)
    {
        var results = conditions.OrderBy(c => c.Position).Select(c => EvaluateCondition(c, data)).ToList();
        var matched = results.Count > 0 && results.All(r => r.Matched);
        return new EvaluationResult(matched, results);
    }

    public static ConditionResult EvaluateCondition(Condition c, InstrumentData data)
    {
        var info = ConditionCatalog.Get(c.Kind);
        var period = c.Period ?? info.DefaultPeriod;
        var closes = data.Closes;
        var f = data.Fundamentals;

        return c.Kind switch
        {
            ConditionKind.PriceChangePct => Compare(c, Indicators.PercentChange(closes, period!.Value), "for lite kurshistorikk"),
            ConditionKind.DrawdownFromHighPct => Compare(c, Indicators.DrawdownFromHigh(closes, period!.Value), "for lite kurshistorikk"),
            ConditionKind.New52WeekLow => Flag(c, Indicators.IsNewLow(closes, ConditionCatalog.TradingDaysPerYear), "under ett års kurshistorikk"),
            ConditionKind.New52WeekHigh => Flag(c, Indicators.IsNewHigh(closes, ConditionCatalog.TradingDaysPerYear), "under ett års kurshistorikk"),
            ConditionKind.PriceVsSmaPct => Compare(c, PriceVsSma(closes, period!.Value), "for lite kurshistorikk"),
            ConditionKind.Rsi => Compare(c, Indicators.Rsi(closes, period!.Value), "for lite kurshistorikk"),
            ConditionKind.GoldenCross => Flag(c, Indicators.Crossed(closes, 50, 200, period!.Value, upward: true), "for lite kurshistorikk"),
            ConditionKind.DeathCross => Flag(c, Indicators.Crossed(closes, 50, 200, period!.Value, upward: false), "for lite kurshistorikk"),
            ConditionKind.PeRatio => Compare(c, f?.PeRatio, "P/E mangler"),
            ConditionKind.MarketCap => Compare(c, f?.MarketCap / Billion, "markedsverdi mangler"),
            ConditionKind.DividendYieldPct => Compare(c, f?.DividendYieldPct, "utbytte mangler"),
            _ => new ConditionResult(c, false, null, $"ukjent betingelse {c.Kind}"),
        };
    }

    private static decimal? PriceVsSma(IReadOnlyList<decimal> closes, int period)
    {
        var sma = Indicators.Sma(closes, period);
        if (sma is null or 0) return null;
        return (closes[^1] / sma.Value - 1m) * 100m;
    }

    private static ConditionResult Compare(Condition c, decimal? actual, string missingReason)
    {
        if (actual is null) return new ConditionResult(c, false, null, missingReason);
        if (c.Threshold is null) return new ConditionResult(c, false, actual, "grenseverdi mangler");
        var matched = c.Operator switch
        {
            ComparisonOperator.LessThan => actual.Value < c.Threshold.Value,
            ComparisonOperator.GreaterThan => actual.Value > c.Threshold.Value,
            _ => false,
        };
        return new ConditionResult(c, matched, actual, null);
    }

    private static ConditionResult Flag(Condition c, bool? value, string missingReason) =>
        value is null
            ? new ConditionResult(c, false, null, missingReason)
            : new ConditionResult(c, value.Value, null, null);
}
