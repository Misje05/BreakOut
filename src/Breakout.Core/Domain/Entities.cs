namespace Breakout.Core.Domain;

/// <summary>A listed share in the screening universe. <see cref="Ticker"/> is the plain exchange symbol (e.g. "EQNR").</summary>
public class Instrument
{
    public int Id { get; set; }
    public required string Ticker { get; set; }
    public required string Name { get; set; }
    /// <summary>Exchange code. Only "OSL" (Oslo Børs) is supported for now.</summary>
    public string Exchange { get; set; } = "OSL";
    public bool IsActive { get; set; } = true;
    /// <summary>Which day(s) the instrument is fetched and screened. See <see cref="ScreeningGroups"/>.</summary>
    public ScreeningGroup ScreeningGroup { get; set; } = ScreeningGroup.Daily;
}

public class PriceBar
{
    public int InstrumentId { get; set; }
    public DateOnly Date { get; set; }
    public decimal Open { get; set; }
    public decimal High { get; set; }
    public decimal Low { get; set; }
    public decimal Close { get; set; }
    public long Volume { get; set; }
}

public class FundamentalSnapshot
{
    public int InstrumentId { get; set; }
    public DateOnly AsOf { get; set; }
    public decimal? PeRatio { get; set; }
    /// <summary>Market capitalisation in <see cref="Currency"/>.</summary>
    public decimal? MarketCap { get; set; }
    /// <summary>Dividend yield in percent (4.2 means 4.2 %).</summary>
    public decimal? DividendYieldPct { get; set; }
    public string? Currency { get; set; }
}

public class Strategy
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public bool IsActive { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    /// <summary>
    /// Set after the first screening run for the current rule set. The first run sends one summary
    /// of current matches; later runs only alert on non-match → match transitions.
    /// </summary>
    public DateTimeOffset? InitialRunCompletedAt { get; set; }
    /// <summary>Groups that have had their first overview. Each group gets its own, see <see cref="ScreeningGroups.NeedsInitialRun"/>.</summary>
    public ScreeningGroupSet InitializedGroups { get; set; }
    public List<Condition> Conditions { get; set; } = [];
}

public class Condition
{
    public int Id { get; set; }
    public int StrategyId { get; set; }
    public int Position { get; set; }
    public ConditionKind Kind { get; set; }
    public ComparisonOperator Operator { get; set; }
    public decimal? Threshold { get; set; }
    public int? Period { get; set; }
}

public enum ComparisonOperator
{
    LessThan = 0,
    GreaterThan = 1,
}

public class StrategyMatchState
{
    public int StrategyId { get; set; }
    public int InstrumentId { get; set; }
    public bool IsMatching { get; set; }
    public DateTimeOffset LastEvaluatedAt { get; set; }
    public DateTimeOffset LastChangedAt { get; set; }
}

public class Signal
{
    public long Id { get; set; }
    public int StrategyId { get; set; }
    public Strategy? Strategy { get; set; }
    public int InstrumentId { get; set; }
    public Instrument? Instrument { get; set; }
    public DateTimeOffset TriggeredAt { get; set; }
    /// <summary>Date of the last price bar the signal was evaluated on.</summary>
    public DateOnly TradingDate { get; set; }
    public required string Message { get; set; }
    public DateTimeOffset? NotifiedAt { get; set; }
    /// <summary>
    /// Part of the first overview when a strategy (or its rules) is activated, not a non-match → match transition.
    /// Shown in signal lists, but excluded from hit-rate statistics.
    /// </summary>
    public bool IsInitial { get; set; }
}

public class ScreeningRun
{
    public long Id { get; set; }
    public ScreeningTrigger Trigger { get; set; }
    /// <summary>Set when a manual run covers one strategy only; null means all active strategies.</summary>
    public int? StrategyId { get; set; }
    /// <summary>The instrument group this run fetches and screens.</summary>
    public ScreeningGroup Group { get; set; }
    public ScreeningRunStatus Status { get; set; }
    public DateTimeOffset RequestedAt { get; set; }
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public string? Summary { get; set; }
    public string? Error { get; set; }
}

public enum ScreeningTrigger { Scheduled = 0, Manual = 1 }

/// <summary>Small key/value store for internal state (e.g. which data provider the stored prices came from).</summary>
public class AppSetting
{
    public required string Key { get; set; }
    public required string Value { get; set; }
}

public enum ScreeningRunStatus { Pending = 0, Running = 1, Completed = 2, Failed = 3 }
