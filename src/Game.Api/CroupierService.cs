namespace Game.Api;

public sealed record CroupierDurations(
    TimeSpan PlaceBets,
    TimeSpan LastBets,
    TimeSpan RienNeVaPlus,
    TimeSpan Spinning,
    TimeSpan Result,
    TimeSpan TableStartDelay)
{
    public static CroupierDurations Read(IConfiguration configuration) => new(
        Seconds(configuration, "PlaceBetsSeconds", 20),
        Seconds(configuration, "LastBetsSeconds", 5),
        Seconds(configuration, "RienNeVaPlusSeconds", 2),
        Seconds(configuration, "SpinningSeconds", 8),
        Seconds(configuration, "ResultSeconds", 5),
        Seconds(configuration, "TableStartDelaySeconds", 10));

    private static TimeSpan Seconds(IConfiguration configuration, string key, int fallback)
    {
        var raw = configuration[$"Croupier:{key}"];
        var parsed = int.TryParse(
            raw,
            System.Globalization.NumberStyles.Integer,
            System.Globalization.CultureInfo.InvariantCulture,
            out var value) && value >= 0;
        return TimeSpan.FromSeconds(parsed ? value : fallback);
    }
}

public sealed class CroupierService(
    GameStore store,
    IWinningNumberSource numbers,
    ILogger<CroupierService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(200));
        do
        {
            try
            {
                foreach (var change in store.AdvanceDue(numbers))
                {
                    GameLog.PhaseChanged(logger, change.TableId, change.RoundId, change.Phase);
                }
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                GameLog.CroupierTickFailed(logger, exception);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
