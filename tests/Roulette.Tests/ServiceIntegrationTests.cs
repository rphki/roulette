using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Roulette.Tests;

public sealed class ServiceIntegrationTests
{
    [Fact]
    public async Task Leaderboard_DuplicateRoundCountsOnce_AndSorts()
    {
        await using var application = new WebApplicationFactory<LeaderboardApiMarker>();
        var client = application.CreateClient();
        var report = new { roundId = "round-1", playerName = "alice", scoreDelta = 5 };

        var first = await client.PostAsJsonAsync("/api/results", report);
        var duplicate = await client.PostAsJsonAsync("/api/results", report);
        var bob = await client.PostAsJsonAsync(
            "/api/results",
            new
            {
                roundId = "round-2",
                results = new[] { new { playerId = "player-bob", playerName = "bob", scoreDelta = 5 } }
            });

        first.EnsureSuccessStatusCode();
        duplicate.EnsureSuccessStatusCode();
        bob.EnsureSuccessStatusCode();
        var rows = await client.GetFromJsonAsync<LeaderboardRow[]>("/api/leaderboard");
        Assert.Equal(
            [new(null, "alice", 5), new("player-bob", "bob", 5)],
            rows!);
    }

    [Theory]
    [InlineData("cautious-1", "Clara")]
    [InlineData("cautious-2", "Carl")]
    [InlineData("cautious-3", "Cora")]
    [InlineData("bold-1", "Bruno")]
    [InlineData("bold-2", "Bella")]
    [InlineData("bold-3", "Boris")]
    public async Task Identity_ComputerPlayers_KeepLoginAndId_AndHaveAName(string login, string name)
    {
        await using var application = new WebApplicationFactory<IdentityApiMarker>();
        using var response = await application.CreateClient().PostAsJsonAsync(
            "/api/login",
            new { username = login, password = "password" });

        var session = await response.Content.ReadFromJsonAsync<IdentityRow>();
        Assert.Equal(new($"npc-{login}", name), session);
    }

    [Fact]
    public async Task Wallet_BalanceAlwaysEqualsLedgerSum_AndOrdersAreIdempotent()
    {
        var path = Path.Combine(Path.GetTempPath(), $"wallet-{Guid.NewGuid():N}.db");
        await using var application = new WebApplicationFactory<WalletApiMarker>()
            .WithWebHostBuilder(builder => builder.UseSetting("Wallet:DatabasePath", path));
        var client = application.CreateClient();

        await Post(client, "/api/accounts/ensure", new { playerId = "p1", playerName = "alice" });
        await Post(
            client,
            "/api/reservations",
            new { betId = "b1", playerId = "p1", amount = 5, roundId = "r1" });
        var payout = new
        {
            entryId = "payout:b1",
            playerId = "p1",
            amount = 10,
            type = "payout",
            roundId = "r1",
            betId = "b1"
        };
        await Post(client, "/api/ledger", payout);
        await Post(client, "/api/ledger", payout);

        var balance = await client.GetFromJsonAsync<WalletBalance>(
            "/api/accounts/p1/balance");
        var ledger = await client.GetFromJsonAsync<WalletEntry[]>(
            "/api/accounts/p1/ledger");
        var entries = Assert.IsType<WalletEntry[]>(ledger);
        Assert.Equal(105, balance!.Balance);
        Assert.Equal(balance.Balance, entries.Sum(entry => entry.Amount));
        Assert.Single(entries, entry => entry.EntryId == "payout:b1");

        // Windows cannot delete a database file while a pooled connection holds it open.
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        File.Delete(path);
    }

    [Fact]
    public Task GameApi_Responses_SendContentSecurityPolicy() => WithGameApi(async client =>
    {
        foreach (var path in new[] { "/", "/app.js" })
        {
            using var response = await client.GetAsync(path);
            response.EnsureSuccessStatusCode();
            var policy = HeaderValue(response, "Content-Security-Policy");
            Assert.Contains("default-src 'self'", policy);
            Assert.Contains("script-src 'self'", policy);
            Assert.Contains("frame-ancestors 'none'", policy);
            Assert.DoesNotContain("'unsafe-inline'", policy);
        }
    });

    [Fact]
    public Task GameApi_Responses_DenyFraming() => WithGameApi(async client =>
    {
        foreach (var path in new[] { "/", "/api/tables" })
        {
            using var response = await client.GetAsync(path);
            Assert.Equal("DENY", HeaderValue(response, "X-Frame-Options"));
        }
    });

    [Fact]
    public Task GameApi_Responses_SendNoSniff() => WithGameApi(async client =>
    {
        foreach (var path in new[] { "/app.js", "/styles.css" })
        {
            using var response = await client.GetAsync(path);
            response.EnsureSuccessStatusCode();
            Assert.Equal("nosniff", HeaderValue(response, "X-Content-Type-Options"));
        }

        using var unauthorized = await client.GetAsync("/api/me");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);
        Assert.Equal("nosniff", HeaderValue(unauthorized, "X-Content-Type-Options"));
    });

    [Fact]
    public Task GameApi_RejectedBets_HaveACode() => WithSignedInPlayer(60, async client =>
    {
        await AssertRejected(client, "classic", "red", 11, HttpStatusCode.BadRequest, "invalid-bet");
        await AssertRejected(client, "none", "red", 1, HttpStatusCode.NotFound, "table-missing");
        for (var bet = 0; bet < 10; bet++)
        {
            using var accepted = await PlaceBet(client, "classic", "red", 10);
            Assert.Equal(HttpStatusCode.Created, accepted.StatusCode);
        }

        await AssertRejected(client, "classic", "red", 1, HttpStatusCode.Conflict, "insufficient-balance");
    });

    [Fact]
    public Task GameApi_LateBet_HasACode() => WithSignedInPlayer(0, client =>
        AssertRejected(client, "classic", "red", 1, HttpStatusCode.Conflict, "round-closed"));

    [Fact]
    public Task GameApi_Receipt_NeedsTheToken_AndShowsOnlyOwnEntries() => WithSignedInPlayer(60, async client =>
    {
        using var aliceBet = await PlaceBet(client, "classic", "red", 5);
        var roundId = (await aliceBet.Content.ReadFromJsonAsync<BetRow>())!.RoundId;
        var alice = client.DefaultRequestHeaders.Authorization;
        await SignIn(client, "bob");
        using var bobBet = await PlaceBet(client, "classic", "black", 2);
        Assert.Equal(roundId, (await bobBet.Content.ReadFromJsonAsync<BetRow>())!.RoundId);

        client.DefaultRequestHeaders.Authorization = null;
        using var anonymous = await client.GetAsync($"/api/rounds/{roundId}/receipt");
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);

        client.DefaultRequestHeaders.Authorization = alice;
        var receipt = await client.GetFromJsonAsync<ReceiptRow>($"/api/rounds/{roundId}/receipt");
        Assert.Equal([new("player-alice", roundId, 5)], receipt!.Bets);
        Assert.Equal([new("player-alice", "stake", -5)], receipt.LedgerEntries);
    });

    private static async Task SignIn(HttpClient client, string username)
    {
        using var login = await client.PostAsJsonAsync("/api/auth/login", new { username, password = "password" });
        var session = await login.Content.ReadFromJsonAsync<SessionRow>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session!.Token);
    }

    private static async Task AssertRejected(
        HttpClient client,
        string table,
        string bet,
        int stake,
        HttpStatusCode status,
        string code)
    {
        using var response = await PlaceBet(client, table, bet, stake);
        Assert.Equal(status, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ErrorRow>();
        Assert.Equal(code, error!.Code);
        Assert.False(string.IsNullOrEmpty(error.Error));
    }

    private static Task<HttpResponseMessage> PlaceBet(HttpClient client, string table, string bet, int stake) =>
        client.PostAsJsonAsync(
            $"/api/tables/{table}/bets",
            new { clientRequestId = Guid.NewGuid().ToString("N"), bet, stake });

    // Game.Api with the real Identity and Wallet services behind it, all in this process.
    private static async Task WithSignedInPlayer(int bettingSeconds, Func<HttpClient, Task> test)
    {
        var directory = Path.Combine(Path.GetTempPath(), $"roulette-bets-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            await using var identity = new WebApplicationFactory<IdentityApiMarker>();
            await using var wallet = new WebApplicationFactory<WalletApiMarker>()
                .WithWebHostBuilder(builder => builder.UseSetting(
                    "Wallet:DatabasePath",
                    Path.Combine(directory, "wallet.db")));
            await using var game = new WebApplicationFactory<Game.Api.GameApiMarker>()
                .WithWebHostBuilder(builder =>
                {
                    builder.UseSetting("Game:DatabasePath", Path.Combine(directory, "roulette.db"));
                    builder.UseSetting("Croupier:PlaceBetsSeconds", $"{bettingSeconds}");
                    builder.UseSetting("Croupier:LastBetsSeconds", "0");
                    builder.UseSetting("Croupier:SpinningSeconds", "60");
                    builder.ConfigureServices(services =>
                    {
                        services.AddHttpClient("identity")
                            .ConfigurePrimaryHttpMessageHandler(() => identity.Server.CreateHandler());
                        services.AddHttpClient("wallet")
                            .ConfigurePrimaryHttpMessageHandler(() => wallet.Server.CreateHandler());
                    });
                });
            var client = game.CreateClient();
            await SignIn(client, "alice");
            await test(client);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Delete(directory, recursive: true);
        }
    }

    private static async Task WithGameApi(Func<HttpClient, Task> test)
    {
        var directory = Path.Combine(Path.GetTempPath(), $"roulette-headers-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            await using var application = new WebApplicationFactory<Game.Api.GameApiMarker>()
                .WithWebHostBuilder(builder => builder.UseSetting(
                    "Game:DatabasePath",
                    Path.Combine(directory, "roulette.db")));
            await test(application.CreateClient());
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Delete(directory, recursive: true);
        }
    }

    private static string HeaderValue(HttpResponseMessage response, string name)
    {
        Assert.True(
            response.Headers.TryGetValues(name, out var values),
            $"{response.RequestMessage!.RequestUri!.AbsolutePath} has no {name} header.");
        return string.Join(", ", values!);
    }

    private static async Task Post(HttpClient client, string path, object body)
    {
        using var response = await client.PostAsJsonAsync(path, body);
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, text);
    }

    private sealed record LeaderboardRow(string? PlayerId, string PlayerName, int Score);
    private sealed record IdentityRow(string PlayerId, string PlayerName);
    private sealed record BetRow(string PlayerId, string RoundId, int Stake);
    private sealed record LedgerRow(string PlayerId, string Type, int Amount);
    private sealed record ReceiptRow(BetRow[] Bets, LedgerRow[] LedgerEntries);
    private sealed record SessionRow(string Token);
    private sealed record ErrorRow(string Code, string Error);
    private sealed record WalletBalance(int Balance);
    private sealed record WalletEntry(string EntryId, int Amount);
}
