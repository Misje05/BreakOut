using Breakout.Core.Commands;

namespace Breakout.Core.Tests;

public class BotCallbackTests
{
    [Fact]
    public void Round_trips_strategy_callback()
    {
        var data = BotCallback.ForStrategy(BotCallback.Pause, 42).ToString();
        Assert.Equal("pause:42", data);

        var parsed = BotCallback.TryParse(data);
        Assert.NotNull(parsed);
        Assert.Equal(BotCallback.Pause, parsed.Action);
        Assert.Equal(42, parsed.StrategyId);
    }

    [Fact]
    public void Run_all_has_no_strategy_id()
    {
        var parsed = BotCallback.TryParse("kjor:alle");
        Assert.NotNull(parsed);
        Assert.Equal(BotCallback.Run, parsed.Action);
        Assert.Equal(BotCallback.AllActive, parsed.Argument);
        Assert.Null(parsed.StrategyId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("kjor")]
    [InlineData(":3")]
    [InlineData("kjor:")]
    public void Rejects_malformed_data(string? data) => Assert.Null(BotCallback.TryParse(data));

    [Fact]
    public void Rejects_data_over_telegram_limit() =>
        Assert.Null(BotCallback.TryParse("kjor:" + new string('1', 60)));

    [Theory]
    [InlineData("pause:0")]
    [InlineData("pause:-3")]
    [InlineData("pause:abc")]
    [InlineData("pause: 3")]
    public void Invalid_strategy_ids_are_null(string data) => Assert.Null(BotCallback.TryParse(data)!.StrategyId);
}

public class BotCallbackGroupTests
{
    [Fact]
    public void Round_trips_group_callback()
    {
        var data = BotCallback.ForGroup(BotCallback.RunGroup, Breakout.Core.Domain.ScreeningGroup.Sunday).ToString();
        Assert.Equal("kjorgruppe:sunday", data);
        Assert.Equal(Breakout.Core.Domain.ScreeningGroup.Sunday, BotCallback.TryParse(data)!.Group);
        Assert.Null(BotCallback.TryParse("gruppe:friday")!.Group);
    }
}
