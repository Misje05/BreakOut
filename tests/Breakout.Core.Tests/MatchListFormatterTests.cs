using Breakout.Core.Domain;
using Breakout.Core.Screening;

namespace Breakout.Core.Tests;

public class MatchListFormatterTests
{
    private static readonly Condition LowPe = new() { Kind = ConditionKind.PeRatio, Operator = ComparisonOperator.LessThan, Threshold = 10 };

    private static CurrentMatch Match(string ticker, string name, decimal pe, DateOnly since) =>
        new(new Instrument { Ticker = ticker, Name = name },
            new EvaluationResult(true, [new ConditionResult(LowPe, true, pe, null)]),
            since);

    [Fact]
    public void Lists_matches_with_actual_values_and_since_date_sorted_by_ticker()
    {
        var text = MatchListFormatter.Format("Billig", isActive: true, hasRun: true,
        [
            Match("NHY", "Norsk Hydro", 8.4m, new DateOnly(2026, 12, 16)),
            Match("EQNR", "Equinor", 7.2m, new DateOnly(2026, 12, 3)),
        ]);

        Assert.Equal(
            "🎯 Billig: 2 treff\n" +
            "• Equinor (EQNR) · P/E 7,2 · matcher siden 03.12\n" +
            "• Norsk Hydro (NHY) · P/E 8,4 · matcher siden 16.12",
            text);
    }

    [Fact]
    public void No_matches() =>
        Assert.Equal("Ingen aksjer matcher Billig nå.", MatchListFormatter.Format("Billig", true, true, []));

    [Fact]
    public void Strategy_that_has_not_run_says_so()
    {
        Assert.StartsWith("⏳ Billig har ikke kjørt ennå", MatchListFormatter.Format("Billig", true, false, []));
        Assert.StartsWith("⏸ Billig er pauset og har ikke kjørt ennå", MatchListFormatter.Format("Billig", false, false, []));
    }

    [Fact]
    public void Paused_strategy_is_marked_as_stale()
    {
        var text = MatchListFormatter.Format("Billig", false, true, [Match("EQNR", "Equinor", 7.2m, new DateOnly(2026, 12, 3))]);
        Assert.StartsWith("🎯 Billig: 1 treff (pauset, viser treff fra siste kjøring)", text);
    }

    [Fact]
    public void Long_lists_are_capped()
    {
        var matches = Enumerable.Range(0, 45).Select(i => Match($"T{i:00}", $"Aksje {i}", 5m, new DateOnly(2026, 12, 1))).ToList();
        var text = MatchListFormatter.Format("Billig", true, true, matches);
        Assert.Equal(MatchListFormatter.MaxLines, text.Split('\n').Count(l => l.StartsWith("• ")));
        Assert.EndsWith("… og 5 til (se webappen).", text);
    }

    [Fact]
    public void Chunk_packs_blocks_into_few_messages()
    {
        var chunks = MatchListFormatter.Chunk(["aaaa", "bbbb", "cccc"], maxLength: 10);
        Assert.Equal(["aaaa\n\nbbbb", "cccc"], chunks);
    }

    [Fact]
    public void Chunk_splits_an_oversized_block_on_lines()
    {
        var chunks = MatchListFormatter.Chunk(["header\nline 1\nline 2"], maxLength: 13);
        Assert.Equal(["header\nline 1", "line 2"], chunks);
        Assert.All(chunks, c => Assert.True(c.Length <= 13));
    }

    [Fact]
    public void Chunk_of_nothing_is_empty() => Assert.Empty(MatchListFormatter.Chunk([]));
}

public class MatchListWeekendTests
{
    private static readonly Condition LowPe = new() { Kind = ConditionKind.PeRatio, Operator = ComparisonOperator.LessThan, Threshold = 10 };

    [Fact]
    public void Weekend_stock_shows_price_date_daily_stock_does_not()
    {
        var result = new EvaluationResult(true, [new ConditionResult(LowPe, true, 6m, null)]);
        var text = MatchListFormatter.Format("Billig", true, true,
        [
            new CurrentMatch(new Instrument { Ticker = "AKSO", Name = "Aker Solutions", ScreeningGroup = ScreeningGroup.Saturday },
                result, new DateOnly(2026, 12, 12), PriceDate: new DateOnly(2026, 12, 11)),
            new CurrentMatch(new Instrument { Ticker = "EQNR", Name = "Equinor" },
                result, new DateOnly(2026, 12, 16), PriceDate: new DateOnly(2026, 12, 17)),
        ]);

        Assert.Contains("• Aker Solutions (AKSO) · P/E 6 · matcher siden 12.12 · kurs fra 11.12", text);
        Assert.Contains("• Equinor (EQNR) · P/E 6 · matcher siden 16.12\n", text + "\n");
    }
}
