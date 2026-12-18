using Breakout.Core.Domain;

namespace Breakout.Core.Tests;

public class ScreeningGroupTests
{
    [Theory]
    [InlineData(DayOfWeek.Monday, ScreeningGroup.Daily)]
    [InlineData(DayOfWeek.Tuesday, ScreeningGroup.Daily)]
    [InlineData(DayOfWeek.Wednesday, ScreeningGroup.Daily)]
    [InlineData(DayOfWeek.Thursday, ScreeningGroup.Daily)]
    [InlineData(DayOfWeek.Friday, ScreeningGroup.Daily)]
    [InlineData(DayOfWeek.Saturday, ScreeningGroup.Saturday)]
    [InlineData(DayOfWeek.Sunday, ScreeningGroup.Sunday)]
    public void Group_follows_weekday(DayOfWeek day, ScreeningGroup expected) =>
        Assert.Equal(expected, ScreeningGroups.ForDay(day));

    [Theory]
    [InlineData("2026-12-18", "2026-12-18")] // Friday
    [InlineData("2026-12-19", "2026-12-18")] // Saturday → Friday
    [InlineData("2026-12-20", "2026-12-18")] // Sunday → Friday
    [InlineData("2026-12-21", "2026-12-21")] // Monday
    public void Last_trading_day_on_weekends_is_friday(string day, string expected) =>
        Assert.Equal(DateOnly.Parse(expected), ScreeningGroups.LastTradingDay(DateOnly.Parse(day)));

    [Fact]
    public void Only_active_instruments_in_the_group_are_selected()
    {
        Instrument[] all =
        [
            new() { Ticker = "EQNR", Name = "Equinor" },
            new() { Ticker = "AKSO", Name = "Aker Solutions", ScreeningGroup = ScreeningGroup.Saturday },
            new() { Ticker = "NEL", Name = "Nel", ScreeningGroup = ScreeningGroup.Sunday },
            new() { Ticker = "OLD", Name = "Old", IsActive = false },
        ];

        Assert.Equal(["EQNR"], all.InGroup(ScreeningGroup.Daily).Select(i => i.Ticker));
        Assert.Equal(["AKSO"], all.InGroup(ScreeningGroup.Saturday).Select(i => i.Ticker));
        Assert.Equal(["NEL"], all.InGroup(ScreeningGroup.Sunday).Select(i => i.Ticker));
    }

    [Fact]
    public void Each_group_gets_its_own_first_overview()
    {
        var s = new Strategy { Name = "Test" };
        var now = new DateTimeOffset(2026, 12, 16, 16, 30, 0, TimeSpan.Zero);
        Assert.True(s.NeedsInitialRun(ScreeningGroup.Daily));

        s.MarkInitialized(ScreeningGroup.Daily, now);
        Assert.False(s.NeedsInitialRun(ScreeningGroup.Daily));
        Assert.True(s.NeedsInitialRun(ScreeningGroup.Saturday));
        Assert.True(s.NeedsInitialRun(ScreeningGroup.Sunday));
        Assert.Equal(now, s.InitialRunCompletedAt);

        s.MarkInitialized(ScreeningGroup.Saturday, now.AddDays(3));
        Assert.False(s.NeedsInitialRun(ScreeningGroup.Saturday));
        Assert.True(s.NeedsInitialRun(ScreeningGroup.Sunday));
        Assert.Equal(now, s.InitialRunCompletedAt); // first time is kept
    }

    [Theory]
    [InlineData(ScreeningGroup.Daily, false, 7)]
    [InlineData(ScreeningGroup.Saturday, false, 7)]
    [InlineData(ScreeningGroup.Daily, true, 7)]
    [InlineData(ScreeningGroup.Saturday, true, 14)]
    [InlineData(ScreeningGroup.Sunday, true, 14)]
    public void Weekend_stocks_may_be_older_only_in_views(ScreeningGroup group, bool forDisplay, int expected) =>
        Assert.Equal(expected, ScreeningGroups.MaxBarAgeDays(group, 7, forDisplay));

    [Theory]
    [InlineData("", ScreeningGroup.Daily, true)]
    [InlineData(null, ScreeningGroup.Daily, true)]
    [InlineData(" Saturday ", ScreeningGroup.Saturday, true)]
    [InlineData("sunday", ScreeningGroup.Sunday, true)]
    [InlineData("monday", ScreeningGroup.Daily, false)]
    public void Parses_group_codes(string? code, ScreeningGroup expected, bool ok)
    {
        Assert.Equal(ok, ScreeningGroups.TryParseCode(code, out var g));
        Assert.Equal(expected, g);
    }
}
