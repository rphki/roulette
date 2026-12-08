using Game.Api.Betting;

namespace Roulette.Tests;

public class BettingRulesTests
{
    [Theory]
    [InlineData("even", 2, 5)]
    [InlineData("even", 3, -5)]
    [InlineData("odd", 3, 5)]
    [InlineData("odd", 2, -5)]
    [InlineData("even", 0, -5)]
    [InlineData("odd", 0, -5)]
    [InlineData("red", 1, 5)]
    [InlineData("red", 2, -5)]
    [InlineData("black", 2, 5)]
    [InlineData("black", 1, -5)]
    [InlineData("red", 0, -5)]
    [InlineData("black", 0, -5)]
    [InlineData("number:17", 17, 175)]
    [InlineData("number:17", 16, -5)]
    [InlineData("number:0", 0, 175)]
    public void ScoreDelta_UsesRouletteRules(
        string bet,
        int winningNumber,
        int expected)
    {
        Assert.Equal(expected, BettingRules.ScoreDelta(bet, 5, winningNumber));
    }

    [Theory]
    [InlineData("0", "number:0")]
    [InlineData("36", "number:36")]
    [InlineData("number:7", "number:7")]
    [InlineData("BLACK", "black")]
    public void TryParseBet_NormalizesSupportedBets(string value, string expected)
    {
        Assert.True(BettingRules.TryParseBet(value, out var actual));
        Assert.Equal(expected, actual);
    }
}
