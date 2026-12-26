using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;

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
    private sealed record WalletBalance(int Balance);
    private sealed record WalletEntry(string EntryId, int Amount);
}
