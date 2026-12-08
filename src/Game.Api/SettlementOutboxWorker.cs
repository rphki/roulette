namespace Game.Api;

public sealed class SettlementOutboxWorker(
    GameStore store,
    WalletClient wallet,
    LeaderboardClient leaderboard,
    ILogger<SettlementOutboxWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
        do
        {
            foreach (var roundId in store.PendingSettlementRoundIds())
            {
                try
                {
                    await DeliverRound(roundId, stoppingToken);
                }
                catch (Exception exception) when (
                    exception is HttpRequestException or TaskCanceledException
                    && !stoppingToken.IsCancellationRequested)
                {
                    GameLog.OutboxRetryFailed(logger, roundId, exception);
                }
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task DeliverRound(string roundId, CancellationToken cancellationToken)
    {
        foreach (var order in store.PendingOutbox(roundId))
        {
            if (await wallet.BookAsync(
                order.EntryId,
                order.PlayerId,
                order.Amount,
                order.Type,
                order.RoundId,
                order.BetId,
                cancellationToken))
            {
                store.MarkOutboxDelivered(order.EntryId);
            }
        }

        var round = store.GetRound(roundId);
        if (round is not null
            && !round.LeaderboardReported
            && await leaderboard.ReportAsync(
                roundId,
                store.LeaderboardResults(roundId),
                cancellationToken))
        {
            store.MarkLeaderboardReported(roundId);
        }
    }
}
