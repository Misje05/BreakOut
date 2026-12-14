using Breakout.Core.Domain;
using Breakout.Core.Screening;

namespace Breakout.Core.Tests;

public class StrategyEvaluatorTests
{
    private static readonly Instrument Equinor = new() { Id = 1, Ticker = "EQNR", Name = "Equinor" };

    /// <summary>One year at 100, then a slide to 69 (31 % below the top).</summary>
    private static List<decimal> FallenCloses()
    {
        var closes = Enumerable.Repeat(100m, 260).ToList();
        for (var i = 1; i <= 31; i++) closes.Add(100m - i);
        return closes;
    }

    private static FundamentalSnapshot Fundamentals(decimal? pe = 7.2m, decimal? mc = 720_000_000_000m, decimal? dy = 5m) =>
        new() { InstrumentId = 1, AsOf = new DateOnly(2026, 12, 1), PeRatio = pe, MarketCap = mc, DividendYieldPct = dy, Currency = "NOK" };

    private static List<Condition> FallenGiant() =>
    [
        new() { Position = 0, Kind = ConditionKind.MarketCap, Operator = ComparisonOperator.GreaterThan, Threshold = 50 },
        new() { Position = 1, Kind = ConditionKind.DrawdownFromHighPct, Operator = ComparisonOperator.GreaterThan, Threshold = 30, Period = 252 },
        new() { Position = 2, Kind = ConditionKind.PeRatio, Operator = ComparisonOperator.LessThan, Threshold = 10 },
    ];

    [Fact]
    public void Fallen_giant_matches_and_formats_actual_values()
    {
        var result = StrategyEvaluator.Evaluate(FallenGiant(), new InstrumentData(FallenCloses(), Fundamentals()));

        Assert.True(result.Matched);
        Assert.False(result.HasMissingData);
        Assert.Equal(
            "Fallen kjempe: Equinor (EQNR) · MC 720 mrd · Ned 31 % fra topp · P/E 7,2",
            SignalFormatter.FormatSignal("Fallen kjempe", Equinor, result));
    }

    [Fact]
    public void Fails_when_one_condition_fails()
    {
        var result = StrategyEvaluator.Evaluate(FallenGiant(), new InstrumentData(FallenCloses(), Fundamentals(pe: 12m)));
        Assert.False(result.Matched);
        Assert.False(result.HasMissingData);
    }

    [Fact]
    public void Missing_data_never_matches_and_is_reported()
    {
        var result = StrategyEvaluator.Evaluate(FallenGiant(), new InstrumentData(FallenCloses(), Fundamentals(pe: null)));
        Assert.False(result.Matched);
        Assert.True(result.HasMissingData);
        Assert.Equal("P/E mangler", result.Conditions.Single(c => c.IsMissingData).MissingReason);

        var noHistory = StrategyEvaluator.Evaluate(FallenGiant(), new InstrumentData([100m, 90m], Fundamentals()));
        Assert.False(noHistory.Matched);
        Assert.True(noHistory.HasMissingData);
    }

    [Fact]
    public void Strategy_without_conditions_never_matches()
    {
        Assert.False(StrategyEvaluator.Evaluate([], new InstrumentData(FallenCloses(), Fundamentals())).Matched);
    }

    [Fact]
    public void Boundary_values_are_strict()
    {
        var c = new Condition { Kind = ConditionKind.PeRatio, Operator = ComparisonOperator.LessThan, Threshold = 7.2m };
        Assert.False(StrategyEvaluator.EvaluateCondition(c, new InstrumentData([], Fundamentals())).Matched);
    }

    [Theory]
    [InlineData(ConditionKind.PriceChangePct, ComparisonOperator.LessThan, -30, 63, true)] // 100 → 69 within 63 bars
    [InlineData(ConditionKind.PriceChangePct, ComparisonOperator.LessThan, -40, 63, false)]
    [InlineData(ConditionKind.PriceVsSmaPct, ComparisonOperator.LessThan, 0, 50, true)]   // below SMA50
    [InlineData(ConditionKind.Rsi, ComparisonOperator.LessThan, 30, 14, true)]            // straight decline
    [InlineData(ConditionKind.New52WeekLow, ComparisonOperator.LessThan, null, null, true)]
    [InlineData(ConditionKind.New52WeekHigh, ComparisonOperator.GreaterThan, null, null, false)]
    [InlineData(ConditionKind.DividendYieldPct, ComparisonOperator.GreaterThan, 4, null, true)]
    public void Each_condition_kind_evaluates(ConditionKind kind, ComparisonOperator op, int? threshold, int? period, bool expected)
    {
        var c = new Condition { Kind = kind, Operator = op, Threshold = (decimal?)threshold, Period = period };
        var r = StrategyEvaluator.EvaluateCondition(c, new InstrumentData(FallenCloses(), Fundamentals()));
        Assert.Null(r.MissingReason);
        Assert.Equal(expected, r.Matched);
    }

    [Fact]
    public void Catalog_covers_every_kind_and_validates()
    {
        foreach (var kind in Enum.GetValues<ConditionKind>())
            Assert.True(ConditionCatalog.IsKnown(kind), $"{kind} missing from catalog");

        Assert.NotNull(ConditionCatalog.Validate(new Condition { Kind = ConditionKind.PeRatio }));
        Assert.Null(ConditionCatalog.Validate(new Condition { Kind = ConditionKind.GoldenCross }));
        Assert.NotNull(ConditionCatalog.Validate(new Condition { Kind = ConditionKind.Rsi, Threshold = 30, Period = 1 }));
    }

    [Fact]
    public void Describes_rules()
    {
        var s = new Strategy { Name = "Fallen kjempe", Conditions = FallenGiant() };
        Assert.Equal("Markedsverdi > 50 mrd + Ned fra topp (252 d) > 30 % + P/E < 10", SignalFormatter.DescribeStrategy(s));
    }
}
