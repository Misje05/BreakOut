using System.Globalization;
using Breakout.Core.Domain;

namespace Breakout.Core.Screening;

/// <summary>Norwegian text for rules and alerts. Uses a fixed number format so output never depends on OS locale data.</summary>
public static class SignalFormatter
{
    private static readonly NumberFormatInfo Nb = new()
    {
        NumberDecimalSeparator = ",",
        NumberGroupSeparator = " ",
        NegativeSign = "−",
    };

    public static string Number(decimal value, int decimals = 1)
    {
        var rounded = Math.Round(value, decimals, MidpointRounding.AwayFromZero);
        // Avoid "−0" after rounding.
        if (rounded == 0) rounded = 0;
        return rounded.ToString(decimals == 0 ? "#,0" : "#,0." + new string('#', decimals), Nb);
    }

    /// <summary>"Fallen kjempe: Equinor (EQNR) · Ned 31 % fra topp · P/E 7,2 · MC 720 mrd"</summary>
    public static string FormatSignal(string strategyName, Instrument instrument, EvaluationResult result) =>
        $"{strategyName}: {FormatMatch(instrument, result)}";

    /// <summary>"Equinor (EQNR) · Ned 31 % fra topp · P/E 7,2 · MC 720 mrd"</summary>
    public static string FormatMatch(Instrument instrument, EvaluationResult result)
    {
        var details = FormatDetails(result);
        var name = $"{instrument.Name} ({instrument.Ticker})";
        return details.Length == 0 ? name : $"{name} · {details}";
    }

    /// <summary>Just the actual values, e.g. "Ned 31 % fra topp · P/E 7,2".</summary>
    public static string FormatDetails(EvaluationResult result) =>
        string.Join(" · ", result.Conditions.Select(FormatActual).OfType<string>());

    /// <summary>The instrument's actual value for one condition, e.g. "P/E 7,2".</summary>
    public static string? FormatActual(ConditionResult r)
    {
        var c = r.Condition;
        var v = r.ActualValue;
        return c.Kind switch
        {
            ConditionKind.PriceChangePct when v is not null =>
                $"{(v < 0 ? "Ned" : "Opp")} {Number(Math.Abs(v.Value), 0)} % siste {c.Period} dager",
            ConditionKind.DrawdownFromHighPct when v is not null => $"Ned {Number(v.Value, 0)} % fra topp",
            ConditionKind.New52WeekLow when r.Matched => "Ny 52-ukers bunn",
            ConditionKind.New52WeekHigh when r.Matched => "Ny 52-ukers topp",
            ConditionKind.PriceVsSmaPct when v is not null =>
                $"{Number(Math.Abs(v.Value))} % {(v < 0 ? "under" : "over")} SMA{c.Period}",
            ConditionKind.Rsi when v is not null => $"RSI {Number(v.Value)}",
            ConditionKind.GoldenCross when r.Matched => "Golden cross",
            ConditionKind.DeathCross when r.Matched => "Death cross",
            ConditionKind.PeRatio when v is not null => $"P/E {Number(v.Value)}",
            ConditionKind.MarketCap when v is not null => $"MC {Number(v.Value, v >= 100 ? 0 : 1)} mrd",
            ConditionKind.DividendYieldPct when v is not null => $"Utbytte {Number(v.Value)} %",
            _ => null,
        };
    }

    /// <summary>The rule itself, e.g. "P/E < 10" or "Ned fra topp (252 d) > 30 %".</summary>
    public static string DescribeCondition(Condition c)
    {
        var info = ConditionCatalog.Get(c.Kind);
        var label = info.Label;
        if (c.Kind == ConditionKind.PriceVsSmaPct) label = $"Avstand til SMA{c.Period}";
        else if (info.DefaultPeriod is not null && c.Period is not null) label += $" ({c.Period} d)";

        if (info.IsBoolean) return label;

        var op = c.Operator == ComparisonOperator.LessThan ? "<" : ">";
        var unit = info.Unit is null ? "" : " " + info.Unit;
        return $"{label} {op} {Number(c.Threshold ?? 0, 2)}{unit}";
    }

    public static string DescribeStrategy(Strategy s) =>
        string.Join(" + ", s.Conditions.OrderBy(c => c.Position).Select(DescribeCondition));
}
