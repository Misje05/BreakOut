using System.Text.Json;
using Breakout.Infrastructure.MarketData;
using Microsoft.Extensions.Time.Testing;

namespace Breakout.Infrastructure.Tests;

public class EodhdParsingTests
{
    // Shape copied from a real /api/eod response (demo key, AAPL.US).
    private const string EodJson = """
        [{"date":"2026-12-08","open":350.63,"high":354.7,"low":348.16,"close":354.05,"adjusted_close":354.05,"volume":38083153},
         {"date":"2026-12-09","open":353.56,"high":353.85,"low":348.14,"close":352.27,"adjusted_close":352.27,"volume":31715296},
         {"date":"2026-12-10","open":null,"high":351.78,"low":340.87,"close":341.43,"adjusted_close":341.43,"volume":40289250}]
        """;

    // Shape copied from a real /api/fundamentals?filter=Highlights response.
    private const string HighlightsJson = """
        {"MarketCapitalization":4921323159552,"MarketCapitalizationMln":4921323.1596,"PERatio":37.7116,"DividendYield":0.0031,"EarningsShare":8.98}
        """;

    [Fact]
    public void Parses_eod_bars_and_skips_incomplete_rows()
    {
        using var doc = JsonDocument.Parse(EodJson);
        var bars = EodhdMarketDataProvider.ParseEod(doc.RootElement);

        Assert.Equal(2, bars.Count);
        Assert.Equal(new DateOnly(2026, 12, 8), bars[0].Date);
        Assert.Equal(354.05m, bars[0].Close);
        Assert.Equal(31715296, bars[1].Volume);
    }

    [Fact]
    public void Error_object_gives_no_bars()
    {
        using var doc = JsonDocument.Parse("""{"error":"Forbidden"}""");
        Assert.Empty(EodhdMarketDataProvider.ParseEod(doc.RootElement));
    }

    [Fact]
    public void Parses_highlights_with_dividend_yield_as_percent()
    {
        using var doc = JsonDocument.Parse(HighlightsJson);
        var f = EodhdMarketDataProvider.ParseHighlights(doc.RootElement)!;

        Assert.Equal(37.7116m, f.PeRatio);
        Assert.Equal(4921323159552m, f.MarketCap);
        Assert.Equal(0.31m, f.DividendYieldPct);
    }

    [Fact]
    public void Zero_pe_means_missing()
    {
        using var doc = JsonDocument.Parse("""{"PERatio":0,"MarketCapitalization":1000}""");
        Assert.Null(EodhdMarketDataProvider.ParseHighlights(doc.RootElement)!.PeRatio);
    }
}

public class ApiCallBudgetTests
{
    [Fact]
    public void Stops_at_limit_and_resets_next_utc_day()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 14, 16, 0, 0, TimeSpan.Zero));
        var budget = new ApiCallBudget(20, clock);

        for (var i = 0; i < 20; i++) Assert.True(budget.TryConsume());
        Assert.False(budget.TryConsume());

        clock.Advance(TimeSpan.FromHours(9)); // past UTC midnight
        Assert.True(budget.TryConsume());
    }

    [Fact]
    public void Expensive_call_is_refused_without_consuming()
    {
        var budget = new ApiCallBudget(20, new FakeTimeProvider());
        for (var i = 0; i < 15; i++) budget.TryConsume();

        Assert.False(budget.TryConsume(10)); // fundamentals cost 10
        Assert.Equal(15, budget.Used);
        Assert.True(budget.TryConsume(5));
    }

    [Fact]
    public void Provider_quota_response_exhausts_budget()
    {
        var budget = new ApiCallBudget(20, new FakeTimeProvider());
        budget.MarkExhausted();
        Assert.False(budget.TryConsume());
    }

    [Fact]
    public void Restored_usage_survives_a_restart_on_the_same_day_only()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero));
        var before = new ApiCallBudget(20, clock);
        for (var i = 0; i < 18; i++) before.TryConsume();
        var stored = before.Snapshot();

        var after = new ApiCallBudget(20, clock); // new process
        after.Restore(stored);
        Assert.Equal(18, after.Used);
        Assert.True(after.TryConsume(2));
        Assert.False(after.TryConsume());

        var nextDay = new ApiCallBudget(20, new FakeTimeProvider(clock.GetUtcNow().AddDays(1)));
        nextDay.Restore(stored);
        Assert.Equal(0, nextDay.Used);
    }

    [Fact]
    public void Restore_never_lowers_the_count()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero));
        var budget = new ApiCallBudget(20, clock);
        for (var i = 0; i < 5; i++) budget.TryConsume();
        budget.Restore(new Breakout.Core.Domain.CallUsage(new DateOnly(2026, 12, 19), 3));
        Assert.Equal(5, budget.Used);
    }
}
