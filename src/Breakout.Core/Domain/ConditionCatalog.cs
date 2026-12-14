namespace Breakout.Core.Domain;

public enum ConditionKind
{
    // Price movement
    PriceChangePct = 0,
    DrawdownFromHighPct = 1,
    New52WeekLow = 2,
    New52WeekHigh = 3,

    // Technical
    PriceVsSmaPct = 10,
    Rsi = 11,
    GoldenCross = 12,
    DeathCross = 13,

    // Fundamental
    PeRatio = 20,
    MarketCap = 21,
    DividendYieldPct = 22,
}

public enum ConditionCategory { PriceMovement, Technical, Fundamental }

/// <summary>
/// Describes a condition kind for UIs (web dropdowns, Telegram) and validation.
/// Boolean kinds ignore operator and threshold.
/// </summary>
public sealed record ConditionKindInfo(
    ConditionKind Kind,
    ConditionCategory Category,
    string Label,
    string Description,
    bool IsBoolean,
    string? Unit,
    int? DefaultPeriod,
    string? PeriodLabel,
    ComparisonOperator DefaultOperator,
    decimal? DefaultThreshold);

public static class ConditionCatalog
{
    public const int TradingDaysPerYear = 252;

    public static readonly IReadOnlyList<ConditionKindInfo> All =
    [
        new(ConditionKind.PriceChangePct, ConditionCategory.PriceMovement, "Kursendring",
            "Prosentvis endring i sluttkurs over perioden (negativ ved fall).",
            false, "%", 63, "handelsdager", ComparisonOperator.LessThan, -30),
        new(ConditionKind.DrawdownFromHighPct, ConditionCategory.PriceMovement, "Ned fra topp",
            "Hvor mange prosent sluttkursen ligger under høyeste sluttkurs i perioden.",
            false, "%", TradingDaysPerYear, "handelsdager", ComparisonOperator.GreaterThan, 30),
        new(ConditionKind.New52WeekLow, ConditionCategory.PriceMovement, "Ny 52-ukers bunn",
            "Sluttkursen er lavere enn alle sluttkurser de foregående 52 ukene.",
            true, null, null, null, ComparisonOperator.LessThan, null),
        new(ConditionKind.New52WeekHigh, ConditionCategory.PriceMovement, "Ny 52-ukers topp",
            "Sluttkursen er høyere enn alle sluttkurser de foregående 52 ukene.",
            true, null, null, null, ComparisonOperator.GreaterThan, null),

        new(ConditionKind.PriceVsSmaPct, ConditionCategory.Technical, "Avstand til glidende snitt",
            "Prosent sluttkursen ligger over (+) eller under (−) det glidende snittet. «over 0» betyr over snittet.",
            false, "%", 50, "dager i snittet", ComparisonOperator.GreaterThan, 0),
        new(ConditionKind.Rsi, ConditionCategory.Technical, "RSI",
            "Relative Strength Index (Wilder).",
            false, null, 14, "dager", ComparisonOperator.LessThan, 30),
        new(ConditionKind.GoldenCross, ConditionCategory.Technical, "Golden cross",
            "50 dagers snitt har krysset over 200 dagers snitt innenfor perioden.",
            true, null, 5, "siste dager", ComparisonOperator.GreaterThan, null),
        new(ConditionKind.DeathCross, ConditionCategory.Technical, "Death cross",
            "50 dagers snitt har krysset under 200 dagers snitt innenfor perioden.",
            true, null, 5, "siste dager", ComparisonOperator.LessThan, null),

        new(ConditionKind.PeRatio, ConditionCategory.Fundamental, "P/E",
            "Pris delt på inntjening siste 12 måneder. Mangler for selskaper med underskudd.",
            false, null, null, null, ComparisonOperator.LessThan, 10),
        new(ConditionKind.MarketCap, ConditionCategory.Fundamental, "Markedsverdi",
            "Markedsverdi i milliarder (i aksjens handelsvaluta, normalt NOK).",
            false, "mrd", null, null, ComparisonOperator.GreaterThan, 10),
        new(ConditionKind.DividendYieldPct, ConditionCategory.Fundamental, "Utbytteavkastning",
            "Utbytte i prosent av kursen.",
            false, "%", null, null, ComparisonOperator.GreaterThan, 4),
    ];

    private static readonly Dictionary<ConditionKind, ConditionKindInfo> ByKind = All.ToDictionary(k => k.Kind);

    public static ConditionKindInfo Get(ConditionKind kind) =>
        ByKind.TryGetValue(kind, out var info) ? info : throw new ArgumentOutOfRangeException(nameof(kind), kind, null);

    public static bool IsKnown(ConditionKind kind) => ByKind.ContainsKey(kind);

    /// <summary>Validates a condition. Returns null when valid, otherwise a Norwegian error message.</summary>
    public static string? Validate(Condition condition)
    {
        if (!IsKnown(condition.Kind)) return $"Ukjent betingelse: {condition.Kind}.";
        var info = Get(condition.Kind);
        if (!Enum.IsDefined(condition.Operator)) return "Ugyldig operator.";
        if (!info.IsBoolean && condition.Threshold is null) return $"{info.Label}: grenseverdi mangler.";
        if (info.DefaultPeriod is not null && condition.Period is { } p && (p < 1 || p > 1000))
            return $"{info.Label}: perioden må være mellom 1 og 1000.";
        if (condition.Kind == ConditionKind.Rsi && condition.Period is < 2)
            return "RSI: perioden må være minst 2.";
        return null;
    }

    /// <summary>Fills in defaults and clears fields the kind does not use, so stored rules are canonical.</summary>
    public static void Normalize(Condition condition)
    {
        var info = Get(condition.Kind);
        condition.Period = info.DefaultPeriod is null ? null : condition.Period ?? info.DefaultPeriod;
        if (info.IsBoolean)
        {
            condition.Threshold = null;
            condition.Operator = info.DefaultOperator;
        }
    }
}
