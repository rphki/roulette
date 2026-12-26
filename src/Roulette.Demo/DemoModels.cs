using System.Text.Json.Serialization;

namespace Roulette.Demo;

/// <summary>Phase lengths. The defaults are the values in Game.Api/appsettings.json.</summary>
public sealed record DemoDurations(
    TimeSpan PlaceBets,
    TimeSpan LastBets,
    TimeSpan RienNeVaPlus,
    TimeSpan Spinning,
    TimeSpan Result,
    TimeSpan TableStartDelay)
{
    public static DemoDurations Default { get; } = new(
        TimeSpan.FromSeconds(5),
        TimeSpan.FromSeconds(5),
        TimeSpan.FromSeconds(1),
        TimeSpan.FromSeconds(8),
        TimeSpan.FromSeconds(5),
        TimeSpan.FromSeconds(10));
}

// The JSON shapes below match what the page reads from the Game.Api routes.
public sealed record DemoResponse(int Status, string Body);
public sealed record DemoError(string? Code, string Error);
public sealed record DemoLogin(string? Username);
public sealed record DemoSession(string Token, string PlayerId, string PlayerName);
public sealed record DemoPlayer(string PlayerId, string PlayerName, int Balance);
public sealed record DemoBalance(string PlayerId, int Balance);
public sealed record DemoBetRequest(string? ClientRequestId, string? Bet, int Stake);
public sealed record DemoBet(
    string BetId,
    string ClientRequestId,
    string RoundId,
    string TableId,
    string PlayerId,
    string PlayerName,
    string Bet,
    int Stake,
    DateTimeOffset AcceptedAt,
    int? ScoreDelta);
public sealed record DemoRound(
    string RoundId,
    string TableId,
    string Status,
    DateTimeOffset OpenedAt,
    DateTimeOffset? ClosedAt,
    int? WinningNumber,
    IReadOnlyList<DemoBet> Bets,
    DateTimeOffset PhaseEndsAt);
public sealed record DemoTableSummary(
    string TableId,
    string Name,
    string RoundId,
    string Status,
    int OpenBetCount,
    int? LastWinningNumber);
public sealed record DemoTableState(
    DemoTableSummary Table,
    DemoRound CurrentRound,
    DemoRound? LastRound,
    IReadOnlyList<DemoBet> OwnOpenBets,
    int? Balance,
    DateTimeOffset ServerNow,
    string Phase,
    DateTimeOffset PhaseEndsAt,
    bool BettingOpen,
    int SpinningSeconds);
public sealed record DemoScore(string PlayerId, string PlayerName, int Score);
public sealed record DemoHistoryItem(
    string RoundId,
    string TableId,
    DateTimeOffset CompletedAt,
    int WinningNumber,
    string BetId,
    string Bet,
    int Stake,
    int ScoreDelta);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(DemoError))]
[JsonSerializable(typeof(DemoLogin))]
[JsonSerializable(typeof(DemoSession))]
[JsonSerializable(typeof(DemoPlayer))]
[JsonSerializable(typeof(DemoBalance))]
[JsonSerializable(typeof(DemoBetRequest))]
[JsonSerializable(typeof(DemoBet))]
[JsonSerializable(typeof(DemoTableState))]
[JsonSerializable(typeof(IReadOnlyList<DemoTableSummary>))]
[JsonSerializable(typeof(IReadOnlyList<DemoScore>))]
[JsonSerializable(typeof(IReadOnlyList<DemoHistoryItem>))]
internal sealed partial class DemoJson : JsonSerializerContext;
