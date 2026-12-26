using System.Text.Json;
using Roulette.Demo;

namespace Roulette.Tests;

public sealed class DemoGameTests
{
    private const string SignedIn = "Bearer demo";
    private readonly ManualTime time = new();
    private int winningNumber = 7;
    private int draws;
    private readonly DemoGame game;
    private readonly DemoApi api;

    public DemoGameTests()
    {
        game = new(time, () =>
        {
            draws++;
            return winningNumber;
        });
        api = new(game);
    }

    [Fact]
    public void Round_RunsThroughAllPhases_AndOpensTheNext()
    {
        var first = Classic().CurrentRound.RoundId;
        Assert.Equal("place-bets", Classic().Phase);
        Pass(5);
        Assert.Equal("last-bets", Classic().Phase);
        Assert.Equal(4, Classic().CurrentRound.Bets.Count);
        Pass(5);
        Assert.Equal("rien-ne-va-plus", Classic().Phase);
        Assert.Null(Classic().CurrentRound.WinningNumber);
        Assert.Equal(0, draws);
        Pass(1);
        Assert.Equal("spinning", Classic().Phase);
        Assert.Equal(1, draws);
        Pass(8);
        Assert.Equal("result", Classic().Phase);
        Assert.Equal(7, Classic().CurrentRound.WinningNumber);
        Assert.Equal(1, draws);
        Assert.Equal(4, game.Leaderboard().Count);
        Pass(5);

        var next = Classic();
        Assert.Equal("place-bets", next.Phase);
        Assert.NotEqual(first, next.CurrentRound.RoundId);
        Assert.Equal(first, next.LastRound!.RoundId);
        Assert.Equal(7, next.Table.LastWinningNumber);
    }

    [Theory]
    [InlineData("red", 5, 105)]
    [InlineData("number:7", 175, 275)]
    [InlineData("black", -5, 95)]
    public void Bet_IsSettled_InBalanceHistoryAndLeaderboard(string bet, int score, int balance)
    {
        Assert.True(game.TryRename("Raphael"));
        Assert.Equal(DemoBetStatus.Accepted, Bet("request-1", bet, 5));
        Assert.Equal(95, game.Player.Balance);
        Assert.Empty(game.History());

        Pass(19);

        Assert.Equal(balance, game.Player.Balance);
        var item = Assert.Single(game.History());
        Assert.Equal(score, item.ScoreDelta);
        Assert.Equal(7, item.WinningNumber);
        Assert.Contains(new DemoScore(DemoGame.PlayerId, "Raphael", score), game.Leaderboard());
    }

    [Fact]
    public void Bet_AfterTheDeadline_IsRejected_EvenBeforeTheNextTick()
    {
        time.Now = time.Now.AddSeconds(9);
        Assert.Equal(DemoBetStatus.Accepted, Bet("in-time", "red", 1));
        time.Now = time.Now.AddSeconds(1);
        Assert.Equal(DemoBetStatus.RoundClosed, Bet("late", "red", 1));
        Assert.Equal(99, game.Player.Balance);
    }

    [Fact]
    public void Bet_AboveTheBalance_IsRejected()
    {
        for (var index = 0; index < 10; index++)
        {
            Assert.Equal(DemoBetStatus.Accepted, Bet($"request-{index}", "red", 10));
        }

        Assert.Equal(DemoBetStatus.InsufficientBalance, Bet("too-much", "red", 1));
        game.TopUp();
        Assert.Equal(DemoBetStatus.Accepted, Bet("after-top-up", "red", 1));
    }

    [Fact]
    public void RepeatedRequest_CountsOnce()
    {
        Assert.Equal(DemoBetStatus.Accepted, Bet("same", "red", 5));
        Assert.Equal(DemoBetStatus.Duplicate, Bet("same", "red", 5));
        Assert.Equal(95, game.Player.Balance);
    }

    [Fact]
    public void Rename_KeepsBalanceAndHistory_AndMayUseTheNameOfAComputerPlayer()
    {
        game.TryRename("Raphael");
        Bet("request-1", "red", 5);
        Pass(19);

        Assert.True(game.TryRename(" Clara "));

        Assert.Equal(new DemoPlayer(DemoGame.PlayerId, "Clara", 105), game.Player);
        Assert.Single(game.History());
        Assert.Equal(
            ["npc-cautious-1", DemoGame.PlayerId],
            game.Leaderboard()
                .Where(row => row.PlayerName == "Clara")
                .Select(row => row.PlayerId)
                .Order());
        Assert.DoesNotContain(game.Leaderboard(), row => row.PlayerName == "Raphael");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    [InlineData("123456789012345678901")]
    public void Name_MustHave1To20Characters(string? name)
    {
        Assert.False(game.TryRename(name));
        var response = Send("POST", "/api/auth/login", JsonSerializer.Serialize(new { username = name }));
        Assert.Equal(400, response.Status);
    }

    [Fact]
    public void ComputerPlayers_KeepBetting_WhenTheirPointsRunOut()
    {
        // Zero loses red and black. A bold player hits it now and then, so many rounds are played.
        winningNumber = 0;
        for (var round = 0; round < 300; round++)
        {
            Pass(24);
            Assert.Equal(4, Classic().LastRound!.Bets.Count);
        }

        Assert.Contains(new DemoScore("npc-cautious-1", "Clara", -300), game.Leaderboard());
    }

    [Fact]
    public void ComputerPlayers_HaveNames_AndKeepTheirIds()
    {
        Pass(24);

        Assert.Equal(
            [("npc-cautious-1", "Clara"), ("npc-bold-1", "Bruno"), ("npc-cautious-2", "Carl"), ("npc-bold-2", "Bella")],
            Classic().LastRound!.Bets.Select(bet => (bet.PlayerId, bet.PlayerName)));
        Assert.Equal(
            [("npc-cautious-3", "Cora"), ("npc-bold-3", "Boris")],
            game.GetTable("vip", signedIn: false)!.CurrentRound.Bets.Select(bet => (bet.PlayerId, bet.PlayerName)));
    }

    [Fact]
    public void LongGap_SettlesTheOpenRound_AndStartsOneNewRound()
    {
        var open = Classic().CurrentRound.RoundId;
        Bet("request-1", "red", 5);

        Pass(3600);

        var state = Classic();
        Assert.Equal(open, state.LastRound!.RoundId);
        Assert.Equal(4, state.LastRound.Bets.Count(bet => bet.PlayerId != DemoGame.PlayerId));
        Assert.Equal("place-bets", state.Phase);
        Assert.Equal(time.Now, state.CurrentRound.OpenedAt);
        Assert.Equal(105, game.Player.Balance);
        Assert.Equal(2, draws);
    }

    [Fact]
    public void Vip_StartsLaterThanClassic()
    {
        var vip = game.GetTable("vip", signedIn: false)!;
        Assert.Equal(TimeSpan.FromSeconds(10), vip.PhaseEndsAt - Classic().PhaseEndsAt);
    }

    [Fact]
    public void Api_AnswersWithTheShapesThePageReads()
    {
        Assert.Equal(401, Send("GET", "/api/me").Status);
        var spectator = Send("GET", "/api/tables/classic").Json;
        Assert.Equal(JsonValueKind.Null, spectator.GetProperty("balance").ValueKind);
        Assert.True(spectator.GetProperty("bettingOpen").GetBoolean());

        var login = Send("POST", "/api/auth/login", """{"username":"Raphael"}""");
        Assert.Equal("demo", login.Json.GetProperty("token").GetString());
        var bet = Send(
            "POST",
            "/api/tables/classic/bets",
            """{"clientRequestId":"request-1","bet":"red","stake":5}""",
            SignedIn);
        Assert.Equal(201, bet.Status);
        var table = Send("GET", "/api/tables/classic", null, SignedIn).Json;
        Assert.Equal(95, table.GetProperty("balance").GetInt32());
        Assert.Equal("red", table.GetProperty("ownOpenBets")[0].GetProperty("bet").GetString());

        Pass(19);
        var history = Send("GET", "/api/history", null, SignedIn).Json;
        Assert.Equal(5, history[0].GetProperty("scoreDelta").GetInt32());
        Assert.Equal(400, Send("POST", "/api/auth/login", "no json").Status);
        Assert.Equal(404, Send("POST", "/api/tables/bets", null, SignedIn).Status);
        Assert.Equal(404, Send("GET", "/api/tables/none").Status);
    }

    [Fact]
    public void Api_Errors_HaveACode()
    {
        Assert.Equal("name-needed", Code("GET", "/api/me", null, null));
        Assert.Equal("invalid-name", Code("POST", "/api/auth/login", """{"username":" "}""", null));
        Assert.Equal("table-missing", Code("GET", "/api/tables/none", null, null));
        Assert.Equal("invalid-bet", BetCode("classic", 11));
        Assert.Equal("table-missing", BetCode("none", 1));
        for (var bet = 0; bet < 10; bet++)
        {
            Bet($"request-{bet}", "red", 10);
        }

        Assert.Equal("insufficient-balance", BetCode("classic", 1));
        Pass(10);
        Assert.Equal("round-closed", BetCode("classic", 1));

        string? BetCode(string table, int stake) => Code(
            "POST",
            $"/api/tables/{table}/bets",
            JsonSerializer.Serialize(new { clientRequestId = "code", bet = "red", stake }),
            SignedIn);
        string? Code(string method, string path, string? body, string? authorization) =>
            Send(method, path, body, authorization).Json.GetProperty("code").GetString();
    }

    private DemoTableState Classic() => game.GetTable("classic", signedIn: true)!;

    private DemoBetStatus Bet(string requestId, string bet, int stake) =>
        game.PlaceBet("classic", new(requestId, bet, stake)).Status;

    private void Pass(int seconds)
    {
        time.Now = time.Now.AddSeconds(seconds);
        game.Advance();
    }

    private (int Status, JsonElement Json) Send(
        string method,
        string path,
        string? body = null,
        string? authorization = null)
    {
        var response = api.Handle(method, path, authorization, body);
        return (response.Status, JsonSerializer.Deserialize<JsonElement>(response.Body));
    }

    private sealed class ManualTime : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
