namespace Game.Api.Betting;

public static class BettingRules
{
    private static readonly HashSet<int> RedNumbers =
    [
        1, 3, 5, 7, 9, 12, 14, 16, 18, 19, 21, 23, 25, 27, 30, 32, 34, 36
    ];

    public static bool TryParseBet(string bet, out string normalized)
    {
        normalized = bet.Trim().ToLowerInvariant();
        if (normalized is "even" or "odd" or "red" or "black")
        {
            return true;
        }

        if (normalized.StartsWith("number:", StringComparison.Ordinal)
            && int.TryParse(normalized["number:".Length..], out var n)
            && n is >= 0 and <= 36)
        {
            normalized = $"number:{n}";
            return true;
        }

        if (int.TryParse(normalized, out var plain) && plain is >= 0 and <= 36)
        {
            normalized = $"number:{plain}";
            return true;
        }

        return false;
    }

    public static int ScoreDelta(string bet, int stake, int winningNumber)
    {
        return IsWin(bet, winningNumber) ? Payout(bet, stake) : -stake;
    }

    public static bool IsWin(string bet, int winningNumber)
    {
        return bet switch
        {
            "even" => winningNumber != 0 && winningNumber % 2 == 0,
            "odd" => winningNumber != 0 && winningNumber % 2 == 1,
            "red" => winningNumber != 0 && RedNumbers.Contains(winningNumber),
            "black" => winningNumber != 0 && !RedNumbers.Contains(winningNumber),
            _ when bet.StartsWith("number:", StringComparison.Ordinal)
                => int.Parse(bet["number:".Length..]) == winningNumber,
            _ => false
        };
    }

    public static int Payout(string bet, int stake)
    {
        if (bet.StartsWith("number:", StringComparison.Ordinal))
        {
            return stake * 35;
        }

        return stake;
    }

    public const string RulesVersion = "1.0";
}
