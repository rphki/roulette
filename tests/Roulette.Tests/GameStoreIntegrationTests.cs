using Game.Api;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;

namespace Roulette.Tests;

public sealed class GameStoreIntegrationTests : IDisposable
{
    private readonly string directory = Path.Combine(
        Path.GetTempPath(),
        $"roulette-{Guid.NewGuid():N}");

    [Fact]
    public void SharedRound_SettlesOnce_AndBetRequestIsIdempotent()
    {
        Directory.CreateDirectory(directory);
        var database = Path.Combine(directory, "roulette.db");
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Game:DatabasePath"] = database
            })
            .Build();
        var store = new GameStore(configuration, new TestEnvironment(directory));
        store.Initialize();
        var player = new PlayerIdentity("p1", "alice");

        var first = store.AcceptBet(
            "classic",
            player,
            "request-1",
            "bet-1",
            "red",
            5,
            "stake:bet-1");
        var duplicate = store.AcceptBet(
            "classic",
            player,
            "request-1",
            "different-id",
            "black",
            10,
            "stake:different-id");

        Assert.Equal(AcceptBetStatus.Accepted, first.Status);
        Assert.Equal(AcceptBetStatus.Duplicate, duplicate.Status);
        Assert.Equal(first.Bet, duplicate.Bet);

        var settled = store.CloseAndSettle("classic", new FixedNumber(7), first.Bet!.RoundId);
        var repeated = store.CloseAndSettle("classic", new FixedNumber(2), first.Bet.RoundId);

        Assert.Equal(7, settled.WinningNumber);
        Assert.Equal(settled.RoundId, repeated.RoundId);
        Assert.Equal(settled.WinningNumber, repeated.WinningNumber);
        Assert.Equal(settled.Bets.ToArray(), repeated.Bets.ToArray());
        Assert.Equal(5, settled.Bets.Single().ScoreDelta);
        Assert.Single(store.PendingOutbox(settled.RoundId));
        Assert.NotEqual(
            settled.RoundId,
            store.GetTable("classic")!.Value.Current.RoundId);
    }

    [Fact]
    public void History_ListsNewestSettledBetFirst()
    {
        Directory.CreateDirectory(directory);
        var database = Path.Combine(directory, "roulette.db");
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Game:DatabasePath"] = database
            })
            .Build();
        var store = new GameStore(configuration, new TestEnvironment(directory));
        store.Initialize();
        var player = new PlayerIdentity("p1", "alice");

        var older = store.AcceptBet(
            "classic",
            player,
            "request-1",
            "bet-older",
            "red",
            5,
            "stake:bet-older");
        store.CloseAndSettle("classic", new FixedNumber(7), older.Bet!.RoundId);
        Thread.Sleep(TimeSpan.FromMilliseconds(20));
        var newer = store.AcceptBet(
            "classic",
            player,
            "request-2",
            "bet-newer",
            "black",
            5,
            "stake:bet-newer");
        store.CloseAndSettle("classic", new FixedNumber(0), newer.Bet!.RoundId);

        var history = store.History(player.PlayerId);

        Assert.Equal(["bet-newer", "bet-older"], history.Select(item => item.Bet.BetId).ToArray());
    }

    public void Dispose()
    {
        if (Directory.Exists(directory))
        {
            // Windows cannot delete a database file while a pooled connection holds it open.
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Delete(directory, recursive: true);
        }
    }

    private sealed class FixedNumber(int number) : IWinningNumberSource
    {
        public int Next() => number;
    }

    private sealed class TestEnvironment(string contentRoot) : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "Roulette.Tests";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = contentRoot;
        public string EnvironmentName { get; set; } = "Testing";
        public string ContentRootPath { get; set; } = contentRoot;
        public IFileProvider ContentRootFileProvider { get; set; } =
            new PhysicalFileProvider(contentRoot);
    }
}
