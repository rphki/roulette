namespace Roulette.Rules;

public static class NpcStrategy
{
    public static string PickBet(string strategy, string name, string roundId)
    {
        var hash = HashCode.Combine(name, roundId);
        if (IsBold(strategy))
        {
            return $"number:{Math.Abs(hash % 37)}";
        }

        return hash % 2 == 0 ? "red" : "black";
    }

    public static int Stake(string strategy) => IsBold(strategy) ? 5 : 1;

    private static bool IsBold(string strategy) =>
        strategy.Equals("bold", StringComparison.OrdinalIgnoreCase);
}
