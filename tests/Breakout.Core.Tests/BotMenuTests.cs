using System.Text;
using Breakout.Core.Commands;

namespace Breakout.Core.Tests;

public class BotMenuTests
{
    [Theory]
    [InlineData("meny:strategier", "/strategier")]
    [InlineData("meny:matcher", "/matcher")]
    [InlineData("meny:signaler", "/signaler")]
    [InlineData("meny:kjor", "/kjor")]
    [InlineData("meny:pause", "/pause")]
    [InlineData("meny:fortsett", "/fortsett")]
    [InlineData("meny:hjelp", "/hjelp")]
    [InlineData("meny:vis", "/meny")]
    public void Menu_callbacks_map_to_commands(string data, string command) =>
        Assert.Equal(command, BotMenu.TryParseCallback(BotCallback.TryParse(data)));

    [Theory]
    [InlineData("meny:ukjent")]
    [InlineData("meny:Strategier")]
    [InlineData("pause:3")]
    [InlineData("kjor:alle")]
    public void Unknown_or_other_callbacks_are_not_menu_commands(string data) =>
        Assert.Null(BotMenu.TryParseCallback(BotCallback.TryParse(data)));

    [Fact]
    public void Null_callback_is_not_a_menu_command() => Assert.Null(BotMenu.TryParseCallback(null));

    [Fact]
    public void Every_menu_button_round_trips_and_fits_telegram_limit()
    {
        var items = BotMenu.Rows.SelectMany(r => r).Concat(BotMenu.StrategyActions).Append(BotMenu.Back).ToList();
        Assert.Equal(8, items.Count);
        foreach (var item in items)
        {
            Assert.True(Encoding.UTF8.GetByteCount(item.CallbackData) <= BotCallback.MaxBytes, item.CallbackData);
            Assert.Equal(item.Command, BotMenu.TryParseCallback(BotCallback.TryParse(item.CallbackData)));
        }
    }

    [Fact]
    public void Menu_has_the_expected_layout() =>
        Assert.Equal(
            ["📋 Strategier|🎯 Treff nå", "🔔 Signaler|▶️ Kjør nå", "❓ Hjelp"],
            BotMenu.Rows.Select(r => string.Join("|", r.Select(i => i.Label))));

    [Fact]
    public void Pause_and_resume_are_a_strategies_submenu_not_in_the_main_menu()
    {
        Assert.Equal([BotMenu.Pause, BotMenu.Resume], BotMenu.StrategyActions);
        Assert.DoesNotContain(BotMenu.Rows.SelectMany(r => r), i => i == BotMenu.Pause || i == BotMenu.Resume);
    }

    [Fact]
    public void Largest_strategy_and_group_callbacks_fit_telegram_limit()
    {
        Assert.True(Encoding.UTF8.GetByteCount(BotCallback.ForStrategy(BotCallback.ShowMatches, int.MaxValue).ToString()) <= BotCallback.MaxBytes);
        Assert.True(Encoding.UTF8.GetByteCount(BotCallback.ForGroup(BotCallback.RunGroup, Domain.ScreeningGroup.Saturday).ToString()) <= BotCallback.MaxBytes);
    }

    [Theory]
    [InlineData("Strategier", "/strategier")]
    [InlineData("Treff nå", "/matcher")]
    [InlineData("Signaler", "/signaler")]
    [InlineData("Meny", "/meny")]
    [InlineData("  treff NÅ ", "/matcher")]
    [InlineData("meny", "/meny")]
    public void Keyboard_texts_map_to_commands(string text, string command) =>
        Assert.Equal(command, BotMenu.TryParseKeyboardText(text));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Treff")]
    [InlineData("Strategier nå")]
    [InlineData("/strategier")]
    [InlineData("hei")]
    public void Other_texts_are_not_keyboard_buttons(string? text) => Assert.Null(BotMenu.TryParseKeyboardText(text));

    [Fact]
    public void Every_keyboard_button_maps_to_its_command()
    {
        Assert.Equal(4, BotMenu.KeyboardButtons.Count);
        foreach (var (text, command) in BotMenu.KeyboardButtons)
            Assert.Equal(command, BotMenu.TryParseKeyboardText(text));
    }

    [Theory]
    [InlineData("/pause fallen", "/pause", "fallen")]
    [InlineData("/pause Fallen kjempe", "/pause", "Fallen kjempe")]
    [InlineData("/PAUSE@BreakoutBot  Fallen kjempe ", "/pause", "Fallen kjempe")]
    [InlineData("/matcher", "/matcher", "")]
    [InlineData("  /meny  ", "/meny", "")]
    [InlineData("Treff nå", "/matcher", "")]
    [InlineData("Strategier", "/strategier", "")]
    [InlineData("", "", "")]
    [InlineData("hei der", "hei", "der")]
    public void Parses_commands_and_keyboard_texts(string text, string command, string arg) =>
        Assert.Equal((command, arg), BotMenu.ParseCommand(text));
}
