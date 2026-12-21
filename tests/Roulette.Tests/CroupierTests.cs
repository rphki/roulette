using Game.Api;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;

namespace Roulette.Tests;

public sealed class CroupierTests
{
    [Fact]
    public void Bets_AreAcceptedUntilTheServerDeadline_ThenRejected()
    {
        using var fixture = new StoreFixture(Defaults());
        var player = new PlayerIdentity("p1", "alice");

        var accepted = fixture.Store.AcceptBet(
            "classic",
            player,
            "request-1",
            "bet-1",
            "red",
            5,
            "stake:bet-1");
        fixture.Time.Now = fixture.Time.Now.AddSeconds(25);
        var late = fixture.Store.AcceptBet(
            "classic",
            player,
            "request-late",
            "bet-late",
            "black",
            1,
            "stake:bet-late");

        Assert.Equal(AcceptBetStatus.Accepted, accepted.Status);
        Assert.Equal(AcceptBetStatus.RoundClosed, late.Status);

        fixture.Store.AdvanceDue(new FixedNumber(7));
        Assert.Equal("rien-ne-va-plus", fixture.Store.GetTable("classic")!.Value.Current.Status);
    }

    [Fact]
    public void OverdueClock_DrawsOnce_Settles_AndOpensTheNextRound()
    {
        using var fixture = new StoreFixture(Defaults());
        var player = new PlayerIdentity("p1", "alice");
        var bet = fixture.Store.AcceptBet(
            "classic",
            player,
            "request-1",
            "bet-1",
            "red",
            5,
            "stake:bet-1");
        var source = new CountingSource(7);
        fixture.Time.Now = fixture.Time.Now.AddSeconds(41);

        fixture.Store.AdvanceDue(source);
        var table = fixture.Store.GetTable("classic")!.Value;
        var settled = fixture.Store.GetRound(bet.Bet!.RoundId)!;
        var draws = source.Calls;

        Assert.Equal("place-bets", table.Current.Status);
        Assert.NotEqual(settled.RoundId, table.Current.RoundId);
        Assert.Equal("settled", settled.Status);
        Assert.Equal(7, settled.WinningNumber);
        Assert.Equal(7, settled.WithoutHiddenNumber().WinningNumber);
        Assert.Equal(5, settled.Bets.Single().ScoreDelta);
        Assert.Single(fixture.Store.PendingOutbox(settled.RoundId));
        Assert.Equal(2, draws);

        fixture.Store.AdvanceDue(source);
        Assert.Equal(7, fixture.Store.GetRound(settled.RoundId)!.WinningNumber);
        Assert.Equal(draws, source.Calls);
    }

    [Fact]
    public void Spinning_KeepsTheDrawnNumber_AndShowsItToTheWheel()
    {
        using var fixture = new StoreFixture(Defaults());
        var source = new CountingSource(11);
        fixture.Time.Now = fixture.Time.Now.AddSeconds(26);

        fixture.Store.AdvanceDue(source);
        var closed = fixture.Store.GetTable("classic")!.Value.Current;

        Assert.Equal("rien-ne-va-plus", closed.Status);
        Assert.Null(closed.WinningNumber);
        Assert.Null(closed.WithoutHiddenNumber().WinningNumber);

        fixture.Time.Now = fixture.Time.Now.AddSeconds(2);
        fixture.Store.AdvanceDue(source);
        var spinning = fixture.Store.GetTable("classic")!.Value.Current;
        var draws = source.Calls;
        fixture.Store.AdvanceDue(source);

        Assert.Equal("spinning", spinning.Status);
        Assert.Equal(11, spinning.WinningNumber);
        Assert.Equal(11, spinning.WithoutHiddenNumber().WinningNumber);
        Assert.Equal(11, fixture.Store.GetRound(spinning.RoundId)!.WinningNumber);
        Assert.Equal(2, draws);
        Assert.Equal(draws, source.Calls);
    }

    [Fact]
    public void PhaseDurations_ComeFromConfiguration()
    {
        using var fixture = new StoreFixture(new Dictionary<string, string?>
        {
            ["Croupier:PlaceBetsSeconds"] = "10",
            ["Croupier:LastBetsSeconds"] = "4",
            ["Croupier:RienNeVaPlusSeconds"] = "2",
            ["Croupier:SpinningSeconds"] = "6",
            ["Croupier:ResultSeconds"] = "5"
        });
        var opened = fixture.Store.GetTable("classic")!.Value.Current;
        Assert.Equal(fixture.Time.Now.AddSeconds(10), opened.PhaseEndsAt);

        fixture.Time.Now = fixture.Time.Now.AddSeconds(10);
        fixture.Store.AdvanceDue(new FixedNumber(0));
        var lastBets = fixture.Store.GetTable("classic")!.Value.Current;

        Assert.Equal("last-bets", lastBets.Status);
        Assert.Equal(fixture.Time.Now.AddSeconds(4), lastBets.PhaseEndsAt);
        Assert.Equal(6, fixture.Store.SpinningSeconds);
    }

    [Fact]
    public void Tables_Start_StaggeredByIndexTimesConfiguredDelay()
    {
        using var fixture = new StoreFixture(new Dictionary<string, string?>
        {
            ["Croupier:PlaceBetsSeconds"] = "20",
            ["Croupier:TableStartDelaySeconds"] = "10"
        });
        var classic = fixture.Store.GetTable("classic")!.Value.Current;
        var vip = fixture.Store.GetTable("vip")!.Value.Current;

        Assert.Equal(classic.PhaseEndsAt!.Value.AddSeconds(10), vip.PhaseEndsAt);

        fixture.Time.Now = classic.PhaseEndsAt.Value;
        fixture.Store.AdvanceDue(new FixedNumber(4));

        Assert.Equal("last-bets", fixture.Store.GetTable("classic")!.Value.Current.Status);
        Assert.Equal("place-bets", fixture.Store.GetTable("vip")!.Value.Current.Status);
    }

    [Fact]
    public void Tables_AlreadyInStep_ShiftOnce_AndASecondStartDoesNotShiftAgain()
    {
        using var fixture = new StoreFixture(new Dictionary<string, string?>
        {
            ["Croupier:PlaceBetsSeconds"] = "20",
            ["Croupier:TableStartDelaySeconds"] = "0"
        });
        var classicEnds = fixture.Store.GetTable("classic")!.Value.Current.PhaseEndsAt;
        Assert.Equal(classicEnds, fixture.Store.GetTable("vip")!.Value.Current.PhaseEndsAt);

        var shifted = fixture.Reopen(new Dictionary<string, string?>
        {
            ["Croupier:PlaceBetsSeconds"] = "20",
            ["Croupier:TableStartDelaySeconds"] = "10"
        });
        var vipEnds = shifted.GetTable("vip")!.Value.Current.PhaseEndsAt;
        Assert.Equal(classicEnds!.Value.AddSeconds(10), vipEnds);
        Assert.Equal(classicEnds, shifted.GetTable("classic")!.Value.Current.PhaseEndsAt);

        var again = fixture.Reopen(new Dictionary<string, string?>
        {
            ["Croupier:PlaceBetsSeconds"] = "20",
            ["Croupier:TableStartDelaySeconds"] = "10"
        });
        Assert.Equal(vipEnds, again.GetTable("vip")!.Value.Current.PhaseEndsAt);
    }

    private static Dictionary<string, string?> Defaults() => new()
    {
        ["Croupier:PlaceBetsSeconds"] = "20",
        ["Croupier:LastBetsSeconds"] = "5",
        ["Croupier:RienNeVaPlusSeconds"] = "2",
        ["Croupier:SpinningSeconds"] = "8",
        ["Croupier:ResultSeconds"] = "5",
        ["Croupier:TableStartDelaySeconds"] = "0"
    };

    private sealed class StoreFixture : IDisposable
    {
        private readonly string directory = Path.Combine(
            Path.GetTempPath(),
            $"roulette-{Guid.NewGuid():N}");

        public StoreFixture(Dictionary<string, string?> settings)
        {
            Directory.CreateDirectory(directory);
            settings["Game:DatabasePath"] = Path.Combine(directory, "roulette.db");
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
            Store = new GameStore(configuration, new TestEnvironment(directory), Time);
            Store.Initialize();
        }

        public MutableTime Time { get; } = new()
        {
            Now = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)
        };

        public GameStore Store { get; }

        public GameStore Reopen(Dictionary<string, string?> settings)
        {
            settings["Game:DatabasePath"] = Path.Combine(directory, "roulette.db");
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
            var store = new GameStore(configuration, new TestEnvironment(directory), Time);
            store.Initialize();
            return store;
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
    }

    private sealed class MutableTime : TimeProvider
    {
        public DateTimeOffset Now { get; set; }

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FixedNumber(int number) : IWinningNumberSource
    {
        public int Next() => number;
    }

    private sealed class CountingSource(int number) : IWinningNumberSource
    {
        public int Calls { get; private set; }

        public int Next()
        {
            Calls++;
            return number;
        }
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
