namespace Game.Api;

public sealed class GameApiMarker;

public interface IWinningNumberSource
{
    int Next();
}

public sealed class RandomWinningNumberSource : IWinningNumberSource
{
    public int Next() => Random.Shared.Next(0, 37);
}

public sealed record PlayerIdentity(string PlayerId, string PlayerName);
public sealed record PlaceBetRequest(string ClientRequestId, string Bet, int Stake);
public sealed record LegacyRoundRequest(
    string? PlayerName,
    string Bet,
    int Stake,
    string? ClientRequestId,
    string? TableId);
public sealed record BetView(
    string BetId,
    string ClientRequestId,
    string RoundId,
    string TableId,
    string PlayerId,
    string PlayerName,
    string Bet,
    int Stake,
    DateTimeOffset AcceptedAt,
    int? ScoreDelta,
    string StakeLedgerEntryId,
    string? PayoutLedgerEntryId);
public sealed record RoundView(
    string RoundId,
    string TableId,
    string Status,
    DateTimeOffset OpenedAt,
    DateTimeOffset? ClosedAt,
    int? WinningNumber,
    string RulesVersion,
    IReadOnlyList<BetView> Bets,
    bool LeaderboardReported,
    DateTimeOffset? PhaseEndsAt)
{
    public RoundView WithoutHiddenNumber() =>
        Status is "spinning" or "result" or "settled"
            ? this
            : this with { WinningNumber = null };
}
public sealed record TableSummary(
    string TableId,
    string Name,
    string RoundId,
    string Status,
    int OpenBetCount,
    int? LastWinningNumber);
public sealed record TableState(
    TableSummary Table,
    RoundView CurrentRound,
    RoundView? LastRound,
    IReadOnlyList<BetView> OwnOpenBets,
    int? Balance,
    DateTimeOffset ServerNow,
    string Phase,
    DateTimeOffset? PhaseEndsAt,
    bool BettingOpen,
    int SpinningSeconds);
public sealed record BetDecision(
    string RequestId,
    string? RoundId,
    string PlayerId,
    string Decision,
    string? LedgerEntryId,
    DateTimeOffset CreatedAt);
public sealed record WalletBalance(string PlayerId, int Balance);
public sealed record WalletReservation(
    string BetId,
    string PlayerId,
    int Amount,
    int Status,
    string LedgerEntryId,
    int Balance);
public sealed record WalletLedgerEntry(
    string EntryId,
    string PlayerId,
    int Amount,
    string Type,
    string? RoundId,
    string? BetId,
    DateTimeOffset CreatedAt);
public sealed record HistoryItem(
    string RoundId,
    string TableId,
    DateTimeOffset CompletedAt,
    int WinningNumber,
    string BetId,
    string Bet,
    int Stake,
    int ScoreDelta,
    IReadOnlyList<WalletLedgerEntry> LedgerEntries);
