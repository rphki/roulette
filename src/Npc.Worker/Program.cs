using System.Net.Http.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddHttpClient();
builder.Services.AddHostedService<NpcService>();
await builder.Build().RunAsync();

public sealed class NpcService(
    IConfiguration configuration,
    IHttpClientFactory clients,
    ILogger<NpcService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var gameUrl = configuration["Npc:GameUrl"] ?? "http://localhost:5101";
        var instanceName = configuration["Npc:Name"] ?? "cautious";
        var count = Math.Clamp(configuration.GetValue("Npc:Count", 2), 1, 3);
        var strategy = configuration["Npc:Strategy"] ?? "cautious";
        var table = configuration["Npc:Table"] ?? "classic";
        var actors = Enumerable.Range(1, count)
            .Select(index => new Actor($"{instanceName}-{index}"))
            .ToArray();
        var client = clients.CreateClient();
        client.BaseAddress = new Uri(gameUrl.TrimEnd('/') + "/");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var state = await client.GetFromJsonAsync<TableState>(
                    $"api/tables/{Uri.EscapeDataString(table)}",
                    stoppingToken);
                if (state?.CurrentRound.Status is "place-bets" or "last-bets")
                {
                    foreach (var actor in actors)
                    {
                        await EnsureToken(client, actor, stoppingToken);
                        var requestId = $"npc:{actor.Name}:{state.CurrentRound.RoundId}";
                        var bet = PickBet(strategy, actor.Name, state.CurrentRound.RoundId);
                        using var request = new HttpRequestMessage(
                            HttpMethod.Post,
                            $"api/tables/{Uri.EscapeDataString(table)}/bets");
                        request.Headers.Authorization = new("Bearer", actor.Token);
                        request.Content = JsonContent.Create(new
                        {
                            clientRequestId = requestId,
                            bet,
                            stake = strategy.Equals("bold", StringComparison.OrdinalIgnoreCase) ? 5 : 1
                        });
                        using var response = await client.SendAsync(request, stoppingToken);
                        NpcLog.Bet(
                            logger,
                            actor.Name,
                            table,
                            state.CurrentRound.RoundId,
                            bet,
                            (int)response.StatusCode);
                        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
                        {
                            actor.Token = null;
                        }
                    }
                }
            }
            catch (Exception exception) when (
                exception is HttpRequestException or TaskCanceledException
                && !stoppingToken.IsCancellationRequested)
            {
                NpcLog.Unreachable(logger, exception);
            }

            await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
        }
    }

    private static async Task EnsureToken(
        HttpClient client,
        Actor actor,
        CancellationToken cancellationToken)
    {
        if (actor.Token is not null)
        {
            return;
        }

        using var response = await client.PostAsJsonAsync(
            "api/auth/login",
            new { username = actor.Name, password = "password" },
            cancellationToken);
        response.EnsureSuccessStatusCode();
        actor.Token = (await response.Content.ReadFromJsonAsync<LoginResponse>(
            cancellationToken: cancellationToken))!.Token;
    }

    private static string PickBet(string strategy, string name, string roundId)
    {
        var hash = HashCode.Combine(name, roundId);
        if (strategy.Equals("bold", StringComparison.OrdinalIgnoreCase))
        {
            return $"number:{Math.Abs(hash % 37)}";
        }

        return hash % 2 == 0 ? "red" : "black";
    }

    private sealed class Actor(string name)
    {
        public string Name { get; } = name;
        public string? Token { get; set; }
    }

    private sealed record LoginResponse(string Token);
    private sealed record TableState(CurrentRound CurrentRound);
    private sealed record CurrentRound(string RoundId, string Status);
}

public static partial class NpcLog
{
    [LoggerMessage(
        EventId = 2001,
        Level = LogLevel.Information,
        Message = "NPC bet Name={Name} Table={Table} RoundId={RoundId} Bet={Bet} Status={Status}")]
    public static partial void Bet(
        ILogger logger,
        string name,
        string table,
        string roundId,
        string bet,
        int status);

    [LoggerMessage(
        EventId = 2002,
        Level = LogLevel.Warning,
        Message = "NPC worker could not reach Game.Api")]
    public static partial void Unreachable(ILogger logger, Exception exception);
}
