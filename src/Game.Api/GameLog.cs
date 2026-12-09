namespace Game.Api;

public static partial class GameLog
{
    [LoggerMessage(
        EventId = 1001,
        Level = LogLevel.Information,
        Message = "BetDecision RequestId={RequestId} RoundId={RoundId} PlayerId={PlayerId} Decision={Decision} LedgerEntryId={LedgerEntryId}")]
    public static partial void BetDecision(
        ILogger logger,
        string requestId,
        string? roundId,
        string playerId,
        string decision,
        string? ledgerEntryId);

    [LoggerMessage(
        EventId = 1002,
        Level = LogLevel.Warning,
        Message = "Settlement outbox delivery will retry for RoundId={RoundId}")]
    public static partial void OutboxRetryFailed(
        ILogger logger,
        string roundId,
        Exception exception);

    [LoggerMessage(
        EventId = 1003,
        Level = LogLevel.Information,
        Message = "Croupier Table={Table} RoundId={RoundId} Phase={Phase}")]
    public static partial void PhaseChanged(
        ILogger logger,
        string table,
        string roundId,
        string phase);

    [LoggerMessage(
        EventId = 1004,
        Level = LogLevel.Warning,
        Message = "Croupier tick failed")]
    public static partial void CroupierTickFailed(ILogger logger, Exception exception);
}
