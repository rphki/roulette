using Game.Api.Betting;
using Roulette.Rules;

namespace Roulette.Demo;

public enum DemoBetStatus
{
    Accepted,
    Duplicate,
    Invalid,
    TableMissing,
    RoundClosed,
    InsufficientBalance
}

/// <summary>
/// The whole game for one visitor, in memory. Not thread-safe: the browser calls it from one thread.
/// </summary>
public sealed class DemoGame
{
    public const string PlayerId = "player-local";
    public const int MaxNameLength = 20;
    private const int StartBalance = 100;
    private const int TopUpAmount = 50;
    private static readonly TimeSpan NpcPause = TimeSpan.FromSeconds(1);

    private readonly TimeProvider clock;
    private readonly Func<int> numbers;
    private readonly DemoDurations durations;
    private readonly Account player = new(PlayerId, "Player");
    private readonly List<Account> accounts;
    private readonly List<Table> tables;
    private readonly List<(Bet Bet, Round Round)> history = [];

    public DemoGame(TimeProvider clock, Func<int> numbers, DemoDurations? durations = null)
    {
        this.clock = clock;
        this.numbers = numbers;
        this.durations = durations ?? DemoDurations.Default;
        tables =
        [
            NewTable("classic", "Classic Table", TimeSpan.Zero,
                new("cautious-1", "Clara"), new("bold-1", "Bruno"), new("cautious-2", "Carl"), new("bold-2", "Bella")),
            NewTable("vip", "VIP Table", this.durations.TableStartDelay,
                new("cautious-3", "Cora"), new("bold-3", "Boris"))
        ];
        accounts = [player, .. tables.SelectMany(table => table.Npcs.Select(npc => npc.Account))];
        Advance();
    }

    public DemoPlayer Player => new(player.Id, player.Name, player.Balance);

    /// <summary>The name is only a label. Balance, bets, score and history belong to the fixed ID.</summary>
    public bool TryRename(string? name)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length is 0 or > MaxNameLength)
        {
            return false;
        }

        player.Name = trimmed;
        return true;
    }

    public int TopUp()
    {
        player.Balance += TopUpAmount;
        return player.Balance;
    }

    /// <summary>Brings every table up to the current time.</summary>
    public void Advance()
    {
        foreach (var table in tables)
        {
            AdvanceTable(table);
        }
    }

    public (DemoBetStatus Status, DemoBet? Bet) PlaceBet(string tableId, DemoBetRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.ClientRequestId)
            || request.ClientRequestId.Length > 100
            || request.Stake is < 1 or > 10
            || !BettingRules.TryParseBet(request.Bet ?? string.Empty, out var bet))
        {
            return (DemoBetStatus.Invalid, null);
        }

        var existing = history.Select(item => item.Bet)
            .Concat(tables.SelectMany(item => item.Current.Bets))
            .FirstOrDefault(item => item.Account == player && item.RequestId == request.ClientRequestId);
        if (existing is not null)
        {
            return (DemoBetStatus.Duplicate, View(existing));
        }

        var table = tables.Find(item => item.Id == tableId);
        if (table is null)
        {
            return (DemoBetStatus.TableMissing, null);
        }

        if (!IsBettingOpen(table.Current))
        {
            return (DemoBetStatus.RoundClosed, null);
        }

        if (player.Balance < request.Stake)
        {
            return (DemoBetStatus.InsufficientBalance, null);
        }

        return (
            DemoBetStatus.Accepted,
            View(AddBet(table, player, request.ClientRequestId, bet, request.Stake, clock.GetUtcNow())));
    }

    public IReadOnlyList<DemoTableSummary> Tables() => [.. tables.Select(Summary)];

    public DemoTableState? GetTable(string tableId, bool signedIn)
    {
        var table = tables.Find(item => item.Id == tableId);
        if (table is null)
        {
            return null;
        }

        var round = table.Current;
        return new(
            Summary(table),
            View(round),
            table.Last is null ? null : View(table.Last),
            signedIn ? [.. round.Bets.Where(bet => bet.Account == player).Select(View)] : [],
            signedIn ? player.Balance : null,
            clock.GetUtcNow(),
            round.Status,
            round.PhaseEndsAt,
            IsBettingOpen(round),
            (int)durations.Spinning.TotalSeconds);
    }

    public IReadOnlyList<DemoScore> Leaderboard() =>
    [
        .. accounts
            .Where(account => account.HasPlayed)
            .Select(account => new DemoScore(account.Id, account.Name, account.Score))
            .OrderByDescending(row => row.Score)
            .ThenBy(row => row.PlayerName, StringComparer.OrdinalIgnoreCase)
    ];

    /// <summary>The visitor's settled bets, newest first.</summary>
    public IReadOnlyList<DemoHistoryItem> History() =>
    [
        .. history
            .OrderByDescending(item => item.Bet.AcceptedAt)
            .Select(item => new DemoHistoryItem(
                item.Round.Id,
                item.Bet.TableId,
                item.Round.ClosedAt!.Value,
                item.Round.WinningNumber!.Value,
                item.Bet.Id,
                item.Bet.Value,
                item.Bet.Stake,
                item.Bet.ScoreDelta!.Value))
    ];

    private Table NewTable(string id, string name, TimeSpan startDelay, params Npc[] npcs)
    {
        var round = new Round(id, clock.GetUtcNow());
        round.PhaseEndsAt = round.OpenedAt + durations.PlaceBets + startDelay;
        return new(id, name, startDelay, round, [.. npcs]);
    }

    // Same phases as GameStore.AdvanceTable. Deadlines follow the previous deadline and not the
    // time of the call, so a slow timer does not stretch a round. Rounds missed in a hidden tab
    // are not replayed: the open round is settled, then a new one starts now.
    private void AdvanceTable(Table table)
    {
        var now = clock.GetUtcNow();
        while (now >= table.Current.PhaseEndsAt)
        {
            var round = table.Current;
            var deadline = round.PhaseEndsAt;
            switch (round.Status)
            {
                case "place-bets":
                    round.Status = "last-bets";
                    round.PhaseEndsAt = deadline + durations.LastBets;
                    break;
                case "last-bets":
                    PlaceNpcBets(table, deadline);
                    round.Status = "rien-ne-va-plus";
                    round.PhaseEndsAt = deadline + durations.RienNeVaPlus;
                    break;
                case "rien-ne-va-plus":
                    round.WinningNumber = NextNumber();
                    round.Status = "spinning";
                    round.PhaseEndsAt = deadline + durations.Spinning;
                    break;
                case "spinning":
                    round.Status = "result";
                    round.ClosedAt = deadline;
                    round.PhaseEndsAt = deadline + durations.Result;
                    Settle(round);
                    break;
                default:
                    round.Status = "settled";
                    table.Last = round;
                    var missed = deadline + durations.PlaceBets <= now;
                    table.Current = new(table.Id, missed ? now : deadline);
                    table.Current.PhaseEndsAt = table.Current.OpenedAt
                        + durations.PlaceBets
                        + (missed ? table.StartDelay : TimeSpan.Zero);
                    break;
            }
        }

        if (IsBettingOpen(table.Current))
        {
            PlaceNpcBets(table, now);
        }
    }

    // The computer players bet one after the other, so a visitor can watch the bets come in.
    private static void PlaceNpcBets(Table table, DateTimeOffset until)
    {
        var round = table.Current;
        for (var index = 0; index < table.Npcs.Count; index++)
        {
            var npc = table.Npcs[index];
            var due = round.OpenedAt + (NpcPause * index);
            if (due > until || round.Bets.Exists(bet => bet.Account == npc.Account))
            {
                continue;
            }

            var stake = NpcStrategy.Stake(npc.Strategy);
            if (npc.Account.Balance < stake)
            {
                npc.Account.Balance += TopUpAmount;
            }

            AddBet(
                table,
                npc.Account,
                $"npc:{npc.Login}:{round.Id}",
                NpcStrategy.PickBet(npc.Strategy, npc.Login, round.Id),
                stake,
                due);
        }
    }

    private static Bet AddBet(
        Table table,
        Account account,
        string requestId,
        string value,
        int stake,
        DateTimeOffset at)
    {
        account.Balance -= stake;
        var bet = new Bet(requestId, table.Id, table.Current.Id, account, value, stake, at);
        table.Current.Bets.Add(bet);
        return bet;
    }

    private void Settle(Round round)
    {
        foreach (var bet in round.Bets)
        {
            var delta = BettingRules.ScoreDelta(bet.Value, bet.Stake, round.WinningNumber!.Value);
            bet.ScoreDelta = delta;
            bet.Account.Score += delta;
            bet.Account.HasPlayed = true;
            if (delta > 0)
            {
                bet.Account.Balance += bet.Stake + delta;
            }

            if (bet.Account == player)
            {
                history.Add((bet, round));
            }
        }
    }

    private int NextNumber()
    {
        var number = numbers();
        return number is >= 0 and <= 36
            ? number
            : throw new InvalidOperationException("Winning number must be from 0 to 36.");
    }

    private bool IsBettingOpen(Round round)
    {
        var now = clock.GetUtcNow();
        return round.Status switch
        {
            "place-bets" => now < round.PhaseEndsAt + durations.LastBets,
            "last-bets" => now < round.PhaseEndsAt,
            _ => false
        };
    }

    private static DemoTableSummary Summary(Table table) => new(
        table.Id,
        table.Name,
        table.Current.Id,
        table.Current.Status,
        table.Current.Bets.Count,
        table.Last?.WinningNumber);

    private static DemoRound View(Round round) => new(
        round.Id,
        round.TableId,
        round.Status,
        round.OpenedAt,
        round.ClosedAt,
        round.WinningNumber,
        [.. round.Bets.Select(View)],
        round.PhaseEndsAt);

    private static DemoBet View(Bet bet) => new(
        bet.Id,
        bet.RequestId,
        bet.RoundId,
        bet.TableId,
        bet.Account.Id,
        bet.Account.Name,
        bet.Value,
        bet.Stake,
        bet.AcceptedAt,
        bet.ScoreDelta);

    private sealed class Account(string id, string name)
    {
        public string Id { get; } = id;
        public string Name { get; set; } = name;
        public int Balance { get; set; } = StartBalance;
        public int Score { get; set; }
        public bool HasPlayed { get; set; }
    }

    private sealed class Npc(string login, string name)
    {
        // Same login, player ID and name as the account in Identity.Api.
        public string Login { get; } = login;
        public Account Account { get; } = new($"npc-{login}", name);
        public string Strategy { get; } = login.Split('-')[0];
    }

    private sealed class Table(string id, string name, TimeSpan startDelay, Round current, List<Npc> npcs)
    {
        public string Id { get; } = id;
        public string Name { get; } = name;
        public TimeSpan StartDelay { get; } = startDelay;
        public List<Npc> Npcs { get; } = npcs;
        public Round Current { get; set; } = current;
        public Round? Last { get; set; }
    }

    private sealed class Round(string tableId, DateTimeOffset openedAt)
    {
        public string TableId { get; } = tableId;
        public string Id { get; } = Guid.NewGuid().ToString("N");
        public string Status { get; set; } = "place-bets";
        public DateTimeOffset OpenedAt { get; } = openedAt;
        public DateTimeOffset PhaseEndsAt { get; set; }
        public DateTimeOffset? ClosedAt { get; set; }
        public int? WinningNumber { get; set; }
        public List<Bet> Bets { get; } = [];
    }

    private sealed class Bet(
        string requestId,
        string tableId,
        string roundId,
        Account account,
        string value,
        int stake,
        DateTimeOffset acceptedAt)
    {
        public string Id { get; } = Guid.NewGuid().ToString("N");
        public string RequestId { get; } = requestId;
        public string TableId { get; } = tableId;
        public string RoundId { get; } = roundId;
        public Account Account { get; } = account;
        public string Value { get; } = value;
        public int Stake { get; } = stake;
        public DateTimeOffset AcceptedAt { get; } = acceptedAt;
        public int? ScoreDelta { get; set; }
    }
}
