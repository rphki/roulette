using System.Security.Cryptography;
using System.Text;
using Game.Api;
using Game.Api.Betting;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddHealthChecks();
builder.Services.AddSingleton<GameStore>();
builder.Services.AddSingleton<IWinningNumberSource, RandomWinningNumberSource>();
builder.Services.AddSingleton<IdentityClient>();
builder.Services.AddSingleton<WalletClient>();
builder.Services.AddSingleton<LeaderboardClient>();
builder.Services.AddHostedService<SettlementOutboxWorker>();
builder.Services.AddHttpClient("identity", (services, client) =>
{
    var configuration = services.GetRequiredService<IConfiguration>();
    client.BaseAddress = new(configuration["Identity:BaseUrl"] ?? "http://localhost:5103/");
    client.Timeout = TimeSpan.FromSeconds(3);
});
builder.Services.AddHttpClient("wallet", (services, client) =>
{
    var configuration = services.GetRequiredService<IConfiguration>();
    client.BaseAddress = new(configuration["Wallet:BaseUrl"] ?? "http://localhost:5104/");
    client.Timeout = TimeSpan.FromSeconds(3);
});
builder.Services.AddHttpClient("leaderboard", (services, client) =>
{
    var configuration = services.GetRequiredService<IConfiguration>();
    client.BaseAddress = new(configuration["Leaderboard:BaseUrl"] ?? "http://localhost:5102/");
    client.Timeout = TimeSpan.FromSeconds(3);
});

var app = builder.Build();
app.Services.GetRequiredService<GameStore>().Initialize();

app.UseDefaultFiles();
app.UseStaticFiles();
app.MapHealthChecks("/health");

app.MapPost("/api/auth/login", async (
    HttpContext context,
    IHttpClientFactory clients,
    CancellationToken cancellationToken) =>
{
    try
    {
        using var content = new StreamContent(context.Request.Body);
        content.Headers.ContentType = new("application/json");
        using var upstream = await clients.CreateClient("identity").PostAsync(
            "api/login",
            content,
            cancellationToken);
        var body = await upstream.Content.ReadAsStringAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(body) && !upstream.IsSuccessStatusCode)
        {
            return Results.Json(
                new { error = $"Identity.Api returned {(int)upstream.StatusCode}." },
                statusCode: (int)upstream.StatusCode);
        }

        return Results.Content(
            body,
            upstream.Content.Headers.ContentType?.MediaType ?? "application/json",
            Encoding.UTF8,
            (int)upstream.StatusCode);
    }
    catch (HttpRequestException exception)
    {
        return Results.Json(
            new { error = $"Identity.Api unreachable on port 5103: {exception.Message}" },
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
    catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
    {
        return Results.Json(
            new { error = "Identity.Api timed out on port 5103." },
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
});

app.MapPost("/api/auth/logout", async (
    HttpContext context,
    IHttpClientFactory clients,
    CancellationToken cancellationToken) =>
{
    using var request = new HttpRequestMessage(HttpMethod.Post, "api/logout");
    request.Headers.TryAddWithoutValidation(
        "Authorization",
        context.Request.Headers.Authorization.ToString());
    using var response = await clients.CreateClient("identity").SendAsync(request, cancellationToken);
    return Results.StatusCode((int)response.StatusCode);
});

app.MapGet("/api/me", async (
    HttpContext context,
    IdentityClient identity,
    WalletClient wallet,
    CancellationToken cancellationToken) =>
{
    var player = await identity.ValidateAsync(
        context.Request.Headers.Authorization.ToString(),
        cancellationToken);
    if (player is null)
    {
        return Results.Unauthorized();
    }

    var balance = await wallet.EnsureAccountAsync(player, cancellationToken);
    return Results.Ok(new { player.PlayerId, player.PlayerName, balance = balance.Balance });
});

app.MapPost("/api/wallet/topup", async (
    HttpContext context,
    IdentityClient identity,
    WalletClient wallet,
    CancellationToken cancellationToken) =>
{
    var player = await identity.ValidateAsync(
        context.Request.Headers.Authorization.ToString(),
        cancellationToken);
    if (player is null)
    {
        return Results.Unauthorized();
    }

    await wallet.EnsureAccountAsync(player, cancellationToken);
    return Results.Ok(await wallet.TopUpAsync(player.PlayerId, cancellationToken));
});

app.MapGet("/api/tables", (GameStore store) => Results.Ok(store.GetTables()));

app.MapGet("/api/tables/{tableId}", async (
    string tableId,
    HttpContext context,
    GameStore store,
    IdentityClient identity,
    WalletClient wallet,
    CancellationToken cancellationToken) =>
{
    var table = store.GetTable(tableId);
    if (table is null)
    {
        return Results.NotFound();
    }

    PlayerIdentity? player = null;
    WalletBalance? balance = null;
    try
    {
        player = await identity.ValidateAsync(
            context.Request.Headers.Authorization.ToString(),
            cancellationToken);
        if (player is not null)
        {
            balance = await wallet.EnsureAccountAsync(player, cancellationToken);
        }
    }
    catch (HttpRequestException)
    {
        // The public spectator view remains available when a dependency is down.
    }

    var visibleBets = table.Value.Current.Bets
        .Where(bet => bet.PlayerId.StartsWith("npc-", StringComparison.Ordinal)
            || bet.PlayerId == player?.PlayerId)
        .ToArray();
    var current = table.Value.Current with { Bets = visibleBets };
    var own = player is null
        ? []
        : table.Value.Current.Bets.Where(bet => bet.PlayerId == player.PlayerId).ToArray();
    return Results.Ok(new TableState(
        table.Value.Summary,
        current,
        table.Value.Last,
        own,
        balance?.Balance));
});

app.MapPost("/api/tables/{tableId}/bets", async (
    string tableId,
    PlaceBetRequest request,
    HttpContext context,
    GameStore store,
    IdentityClient identity,
    WalletClient wallet,
    ILogger<Program> logger,
    CancellationToken cancellationToken) =>
{
    var player = await identity.ValidateAsync(
        context.Request.Headers.Authorization.ToString(),
        cancellationToken);
    if (player is null)
    {
        return Results.Unauthorized();
    }

    return await PlaceBet(
        tableId,
        request,
        player,
        store,
        wallet,
        logger,
        cancellationToken);
});

app.MapPost("/api/tables/{tableId}/close", async (
    string tableId,
    CloseRoundRequest? request,
    GameStore store,
    IWinningNumberSource winningNumbers,
    WalletClient wallet,
    LeaderboardClient leaderboard,
    CancellationToken cancellationToken) =>
{
    try
    {
        var round = store.CloseAndSettle(tableId, winningNumbers, request?.RoundId);
        var delivery = await DeliverSettlement(
            round,
            store,
            wallet,
            leaderboard,
            cancellationToken);
        return Results.Ok(new { round, delivery.WalletDelivered, delivery.LeaderboardReported });
    }
    catch (KeyNotFoundException)
    {
        return Results.NotFound();
    }
    catch (InvalidOperationException exception)
    {
        return Results.Conflict(new { error = exception.Message });
    }
});

app.MapPost("/api/rounds/{roundId}/close", async (
    string roundId,
    GameStore store,
    IWinningNumberSource winningNumbers,
    WalletClient wallet,
    LeaderboardClient leaderboard,
    CancellationToken cancellationToken) =>
{
    var existing = store.GetRound(roundId);
    if (existing is null)
    {
        return Results.NotFound();
    }

    var round = store.CloseAndSettle(existing.TableId, winningNumbers, roundId);
    var delivery = await DeliverSettlement(
        round,
        store,
        wallet,
        leaderboard,
        cancellationToken);
    return Results.Ok(new { round, delivery.WalletDelivered, delivery.LeaderboardReported });
});

app.MapPost("/api/rounds", async (
    LegacyRoundRequest request,
    HttpContext context,
    GameStore store,
    IdentityClient identity,
    WalletClient wallet,
    LeaderboardClient leaderboard,
    IWinningNumberSource winningNumbers,
    ILogger<Program> logger,
    CancellationToken cancellationToken) =>
{
    var player = await identity.ValidateAsync(
        context.Request.Headers.Authorization.ToString(),
        cancellationToken);
    if (player is null)
    {
        return Results.Unauthorized();
    }

    var tableId = request.TableId ?? "classic";
    var clientRequestId = request.ClientRequestId ?? Guid.NewGuid().ToString("N");
    var betResult = await PlaceBet(
        tableId,
        new(clientRequestId, request.Bet, request.Stake),
        player,
        store,
        wallet,
        logger,
        cancellationToken);
    var bet = store.FindBet(player.PlayerId, clientRequestId);
    if (bet is null)
    {
        return betResult;
    }

    var round = store.CloseAndSettle(tableId, winningNumbers, bet.RoundId);
    var delivery = await DeliverSettlement(
        round,
        store,
        wallet,
        leaderboard,
        cancellationToken);
    var settledBet = round.Bets.Single(item => item.BetId == bet.BetId);
    return Results.Ok(new
    {
        roundId = round.RoundId,
        round.WinningNumber,
        settledBet.ScoreDelta,
        leaderboardReported = delivery.LeaderboardReported
    });
});

app.MapGet("/api/leaderboard", async (
    LeaderboardClient leaderboard,
    CancellationToken cancellationToken) =>
{
    using var response = await leaderboard.GetAsync(cancellationToken);
    if (response is null || !response.IsSuccessStatusCode)
    {
        return Results.Json(
            new { error = "Leaderboard service is unavailable." },
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }

    var json = await response.Content.ReadAsStringAsync(cancellationToken);
    return Results.Content(json, "application/json");
});

app.MapGet("/api/history", async (
    HttpContext context,
    GameStore store,
    IdentityClient identity,
    WalletClient wallet,
    CancellationToken cancellationToken) =>
{
    var player = await identity.ValidateAsync(
        context.Request.Headers.Authorization.ToString(),
        cancellationToken);
    if (player is null)
    {
        return Results.Unauthorized();
    }

    var ledger = await wallet.LedgerAsync(player.PlayerId, cancellationToken);
    var result = store.History(player.PlayerId)
        .Select(item => new HistoryItem(
            item.Round.RoundId,
            item.Round.TableId,
            item.Round.ClosedAt!.Value,
            item.Round.WinningNumber!.Value,
            item.Bet.BetId,
            item.Bet.Bet,
            item.Bet.Stake,
            item.Bet.ScoreDelta!.Value,
            ledger.Where(entry => entry.BetId == item.Bet.BetId).ToArray()))
        .ToArray();
    return Results.Ok(result);
});

app.MapGet("/api/rounds/{roundId}/receipt", async (
    string roundId,
    HttpContext context,
    GameStore store,
    IdentityClient identity,
    WalletClient wallet,
    CancellationToken cancellationToken) =>
{
    var player = await identity.ValidateAsync(
        context.Request.Headers.Authorization.ToString(),
        cancellationToken);
    if (player is null)
    {
        return Results.Unauthorized();
    }

    var round = store.GetRound(roundId);
    if (round is null)
    {
        return Results.NotFound();
    }

    var ownBets = round.Bets.Where(bet => bet.PlayerId == player.PlayerId).ToArray();
    if (ownBets.Length == 0)
    {
        return Results.Forbid();
    }

    var ledger = await wallet.LedgerAsync(player.PlayerId, cancellationToken);
    return Results.Ok(new
    {
        round.RoundId,
        round.TableId,
        round.OpenedAt,
        round.ClosedAt,
        round.WinningNumber,
        round.RulesVersion,
        bets = ownBets,
        ledgerEntries = ledger.Where(entry => entry.RoundId == roundId).ToArray()
    });
});

app.MapGet("/api/monitoring/alerts", (GameStore store) => Results.Ok(store.GetAlerts()));

app.Run();

static async Task<IResult> PlaceBet(
    string tableId,
    PlaceBetRequest request,
    PlayerIdentity player,
    GameStore store,
    WalletClient wallet,
    ILogger logger,
    CancellationToken cancellationToken)
{
    if (string.IsNullOrWhiteSpace(request.ClientRequestId)
        || request.ClientRequestId.Length > 100
        || request.Stake is < 1 or > 10
        || !BettingRules.TryParseBet(request.Bet ?? string.Empty, out var normalizedBet))
    {
        return Results.BadRequest(new { error = "Use a request ID, a valid bet, and a stake from 1 to 10." });
    }

    var now = DateTimeOffset.UtcNow;
    var existing = store.FindBet(player.PlayerId, request.ClientRequestId);
    if (existing is not null)
    {
        var duplicate = new BetDecision(
            request.ClientRequestId,
            existing.RoundId,
            player.PlayerId,
            "duplicate",
            existing.StakeLedgerEntryId,
            now);
        LogDecision(logger, duplicate);
        store.RecordDecision(duplicate);
        return Results.Ok(existing);
    }

    var table = store.GetTable(tableId);
    if (table is null)
    {
        return Results.NotFound(new { error = "Table not found." });
    }

    await wallet.EnsureAccountAsync(player, cancellationToken);
    var betId = StableBetId(player.PlayerId, request.ClientRequestId);
    var reservation = await wallet.ReserveAsync(
        betId,
        player.PlayerId,
        request.Stake,
        table.Value.Current.RoundId,
        cancellationToken);
    if (reservation is null)
    {
        var rejected = new BetDecision(
            request.ClientRequestId,
            table.Value.Current.RoundId,
            player.PlayerId,
            "rejected-insufficient-funds",
            null,
            now);
        LogDecision(logger, rejected);
        store.RecordDecision(rejected);
        return Results.Conflict(new { error = "Insufficient balance." });
    }

    var result = store.AcceptBet(
        tableId,
        player,
        request.ClientRequestId,
        betId,
        normalizedBet,
        request.Stake,
        reservation.LedgerEntryId);
    if (result.Status is AcceptBetStatus.RoundClosed or AcceptBetStatus.TableMissing)
    {
        await wallet.ReleaseAsync(betId, cancellationToken);
        var rejected = new BetDecision(
            request.ClientRequestId,
            table.Value.Current.RoundId,
            player.PlayerId,
            "rejected-round-closed",
            reservation.LedgerEntryId,
            now);
        LogDecision(logger, rejected);
        store.RecordDecision(rejected);
        return result.Status == AcceptBetStatus.TableMissing
            ? Results.NotFound()
            : Results.Conflict(new { error = "Round is closed." });
    }

    var decision = new BetDecision(
        request.ClientRequestId,
        result.Bet!.RoundId,
        player.PlayerId,
        result.Status == AcceptBetStatus.Duplicate ? "duplicate" : "accepted",
        result.Bet.StakeLedgerEntryId,
        now);
    LogDecision(logger, decision);
    store.RecordDecision(decision);
    return result.Status == AcceptBetStatus.Accepted
        ? Results.Created($"/api/rounds/{result.Bet.RoundId}", result.Bet)
        : Results.Ok(result.Bet);
}

static void LogDecision(ILogger logger, BetDecision decision)
{
    GameLog.BetDecision(
        logger,
        decision.RequestId,
        decision.RoundId,
        decision.PlayerId,
        decision.Decision,
        decision.LedgerEntryId);
}

static string StableBetId(string playerId, string requestId)
{
    var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{playerId}\n{requestId}"));
    return Convert.ToHexString(hash[..16]).ToLowerInvariant();
}

static async Task<SettlementDelivery> DeliverSettlement(
    RoundView round,
    GameStore store,
    WalletClient wallet,
    LeaderboardClient leaderboard,
    CancellationToken cancellationToken)
{
    var walletDelivered = true;
    foreach (var order in store.PendingOutbox(round.RoundId))
    {
        try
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
            else
            {
                walletDelivered = false;
            }
        }
        catch (HttpRequestException)
        {
            walletDelivered = false;
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            walletDelivered = false;
        }
    }

    var leaderboardReported = round.LeaderboardReported
        || await leaderboard.ReportAsync(
            round.RoundId,
            store.LeaderboardResults(round.RoundId),
            cancellationToken);
    if (leaderboardReported)
    {
        store.MarkLeaderboardReported(round.RoundId);
    }

    return new(walletDelivered, leaderboardReported);
}

public sealed record CloseRoundRequest(string? RoundId);
public sealed record SettlementDelivery(bool WalletDelivered, bool LeaderboardReported);

public partial class Program;
