using Breakout.Core.Domain;

namespace Breakout.Core.Tests;

public class CallUsageTests
{
    private static readonly DateOnly Today = new(2026, 12, 19);

    [Fact]
    public void Round_trips()
    {
        var u = new CallUsage(Today, 17);
        Assert.Equal("2026-12-19:17", u.ToString());
        Assert.Equal(u, CallUsage.TryParse(u.ToString()));
    }

    [Theory]
    [InlineData(null, 0)]
    [InlineData("garbage", 0)]
    [InlineData("2026-12-18:20", 0)] // yesterday
    [InlineData("2026-12-19:12", 12)]
    public void Used_today_ignores_other_days(string? stored, int expected) =>
        Assert.Equal(expected, CallUsage.UsedOn(stored, Today));

    [Fact]
    public void Estimate_shows_calls_needed_and_left()
    {
        var e = new CallEstimate(ScreeningGroup.Saturday, Instruments: 18, ToFetch: 18, CallsPerInstrument: 1, Used: 0, Limit: 20);
        Assert.Equal(18, e.Needed);
        Assert.Equal(0, e.Shortfall);
        Assert.Equal("Lørdag: 18 aksjer. Bruker ca. 18 kall, 20 av 20 igjen i dag.", e.Describe());
    }

    [Fact]
    public void Estimate_warns_when_quota_is_short()
    {
        var e = new CallEstimate(ScreeningGroup.Sunday, 18, 18, 1, Used: 15, Limit: 20);
        Assert.Equal(13, e.Shortfall);
        Assert.Contains("13 aksjer får ikke ny kurs", e.Describe());
    }

    [Fact]
    public void Estimate_for_rerun_costs_nothing()
    {
        var e = new CallEstimate(ScreeningGroup.Daily, 20, 0, 1, 20, 20);
        Assert.Equal(0, e.Needed);
        Assert.Equal(0, e.Shortfall);
        Assert.Contains("20 er allerede oppdatert", e.Describe());
    }

    [Fact]
    public void Free_sources_use_no_calls() =>
        Assert.Equal("Hverdag: 20 aksjer. Datakilden bruker ingen API-kall.", new CallEstimate(ScreeningGroup.Daily, 20, 20, 0, 0, 20).Describe());
}
