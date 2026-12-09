using Game.Api.Betting;
using Microsoft.Data.Sqlite;

namespace Game.Api;

public sealed class GameStore(
    IConfiguration configuration,
    IWebHostEnvironment environment,
    TimeProvider? time = null)
{
    private readonly string connectionString = BuildConnectionString(configuration, environment);
    private readonly TimeProvider clock = time ?? TimeProvider.System;
    private readonly CroupierDurations durations = CroupierDurations.Read(configuration);
    private readonly object gate = new();
    private static readonly (string Id, string Name)[] TableCatalog =
    [
        ("classic", "Classic Table"),
        ("vip", "VIP Table")
    ];

    public DateTimeOffset UtcNow => clock.GetUtcNow();

    public int SpinningSeconds => (int)durations.Spinning.TotalSeconds;

    public void Initialize()
    {
        SQLitePCL.raw.SetProvider(new SQLitePCL.SQLite3Provider_sqlite3());
        lock (gate)
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText =
                """
                CREATE TABLE IF NOT EXISTS Tables(
                    TableId TEXT PRIMARY KEY,
                    Name TEXT NOT NULL,
                    CurrentRoundId TEXT NOT NULL,
                    LastRoundId TEXT NULL
                );
                CREATE TABLE IF NOT EXISTS Rounds(
                    RoundId TEXT PRIMARY KEY,
                    TableId TEXT NOT NULL,
                    Status TEXT NOT NULL,
                    OpenedAt TEXT NOT NULL,
                    ClosedAt TEXT NULL,
                    WinningNumber INTEGER NULL,
                    RulesVersion TEXT NOT NULL,
                    LeaderboardReported INTEGER NOT NULL DEFAULT 0,
                    PhaseEndsAt TEXT NULL
                );
                CREATE TABLE IF NOT EXISTS Bets(
                    BetId TEXT PRIMARY KEY,
                    ClientRequestId TEXT NOT NULL,
                    RoundId TEXT NOT NULL,
                    TableId TEXT NOT NULL,
                    PlayerId TEXT NOT NULL,
                    PlayerName TEXT NOT NULL,
                    Bet TEXT NOT NULL,
                    Stake INTEGER NOT NULL,
                    AcceptedAt TEXT NOT NULL,
                    ScoreDelta INTEGER NULL,
                    StakeLedgerEntryId TEXT NOT NULL,
                    PayoutLedgerEntryId TEXT NULL,
                    UNIQUE(PlayerId, ClientRequestId)
                );
                CREATE TABLE IF NOT EXISTS Outbox(
                    EntryId TEXT PRIMARY KEY,
                    PlayerId TEXT NOT NULL,
                    Amount INTEGER NOT NULL,
                    Type TEXT NOT NULL,
                    RoundId TEXT NOT NULL,
                    BetId TEXT NOT NULL,
                    DeliveredAt TEXT NULL
                );
                CREATE TABLE IF NOT EXISTS BetDecisions(
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    RequestId TEXT NOT NULL,
                    RoundId TEXT NULL,
                    PlayerId TEXT NOT NULL,
                    Decision TEXT NOT NULL,
                    LedgerEntryId TEXT NULL,
                    CreatedAt TEXT NOT NULL
                );
                CREATE INDEX IF NOT EXISTS IX_Bets_RoundId ON Bets(RoundId);
                CREATE INDEX IF NOT EXISTS IX_Bets_PlayerId ON Bets(PlayerId);
                CREATE INDEX IF NOT EXISTS IX_Decisions_RequestId ON BetDecisions(RequestId);
                """;
            command.ExecuteNonQuery();
            EnsureColumn(connection, "Rounds", "PhaseEndsAt", "TEXT NULL");
            using (var migrate = connection.CreateCommand())
            {
                migrate.CommandText =
                    """
                    UPDATE Rounds
                    SET Status='place-bets', PhaseEndsAt=$at
                    WHERE Status='open'
                    """;
                migrate.Parameters.AddWithValue(
                    "$at",
                    clock.GetUtcNow().Add(durations.PlaceBets).ToString("O"));
                migrate.ExecuteNonQuery();
            }

            var started = clock.GetUtcNow();
            for (var index = 0; index < TableCatalog.Length; index++)
            {
                var (tableId, name) = TableCatalog[index];
                EnsureTable(
                    connection,
                    tableId,
                    name,
                    started.Add(durations.TableStartDelay * index));
            }

            StaggerCurrentRounds(connection);
        }
    }

    public IReadOnlyList<TableSummary> GetTables()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT t.TableId,t.Name,r.RoundId,r.Status,
              (SELECT COUNT(*) FROM Bets b WHERE b.RoundId=r.RoundId),
              (SELECT WinningNumber FROM Rounds lr WHERE lr.RoundId=t.LastRoundId)
            FROM Tables t JOIN Rounds r ON r.RoundId=t.CurrentRoundId
            ORDER BY t.TableId
            """;
        using var reader = command.ExecuteReader();
        var result = new List<TableSummary>();
        while (reader.Read())
        {
            result.Add(new(
                reader.GetString(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                ReadInt32(reader, 4),
                reader.IsDBNull(5) ? null : ReadInt32(reader, 5)));
        }

        return result;
    }

    public (TableSummary Summary, RoundView Current, RoundView? Last)? GetTable(string tableId)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Name,CurrentRoundId,LastRoundId FROM Tables WHERE TableId=$table";
        command.Parameters.AddWithValue("$table", tableId);
        using var reader = command.ExecuteReader();
        if (!reader.Read())
        {
            return null;
        }

        var name = reader.GetString(0);
        var currentId = reader.GetString(1);
        var lastId = reader.IsDBNull(2) ? null : reader.GetString(2);
        reader.Close();
        var current = GetRound(connection, currentId)!;
        var last = lastId is null ? null : GetRound(connection, lastId);
        return (
            new(
                tableId,
                name,
                current.RoundId,
                current.Status,
                current.Bets.Count,
                last?.WinningNumber),
            current,
            last);
    }

    public RoundView? GetRound(string roundId)
    {
        using var connection = Open();
        return GetRound(connection, roundId);
    }

    public BetView? FindBet(string playerId, string clientRequestId)
    {
        using var connection = Open();
        return FindBet(connection, playerId, clientRequestId);
    }

    public AcceptBetResult AcceptBet(
        string tableId,
        PlayerIdentity player,
        string clientRequestId,
        string betId,
        string bet,
        int stake,
        string stakeLedgerEntryId)
    {
        lock (gate)
        {
            using var connection = Open();
            using var transaction = connection.BeginTransaction();
            var existing = FindBet(connection, player.PlayerId, clientRequestId, transaction);
            if (existing is not null)
            {
                transaction.Commit();
                return new(AcceptBetStatus.Duplicate, existing);
            }

            using var roundCommand = connection.CreateCommand();
            roundCommand.Transaction = transaction;
            roundCommand.CommandText =
                """
                SELECT r.RoundId,r.Status,r.PhaseEndsAt
                FROM Tables t JOIN Rounds r ON r.RoundId=t.CurrentRoundId
                WHERE t.TableId=$table
                """;
            roundCommand.Parameters.AddWithValue("$table", tableId);
            using var reader = roundCommand.ExecuteReader();
            if (!reader.Read())
            {
                transaction.Rollback();
                return new(AcceptBetStatus.TableMissing, null);
            }

            var roundId = reader.GetString(0);
            var status = reader.GetString(1);
            var phaseEndsAt = reader.IsDBNull(2) ? (DateTimeOffset?)null : DateTimeOffset.Parse(reader.GetString(2));
            reader.Close();
            if (!IsBettingOpen(status, phaseEndsAt))
            {
                transaction.Rollback();
                return new(AcceptBetStatus.RoundClosed, null);
            }

            var acceptedAt = clock.GetUtcNow();
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText =
                """
                INSERT INTO Bets(
                    BetId,ClientRequestId,RoundId,TableId,PlayerId,PlayerName,Bet,Stake,
                    AcceptedAt,StakeLedgerEntryId)
                VALUES($id,$request,$round,$table,$player,$name,$bet,$stake,$at,$ledger)
                """;
            command.Parameters.AddWithValue("$id", betId);
            command.Parameters.AddWithValue("$request", clientRequestId);
            command.Parameters.AddWithValue("$round", roundId);
            command.Parameters.AddWithValue("$table", tableId);
            command.Parameters.AddWithValue("$player", player.PlayerId);
            command.Parameters.AddWithValue("$name", player.PlayerName);
            command.Parameters.AddWithValue("$bet", bet);
            command.Parameters.AddWithValue("$stake", stake);
            command.Parameters.AddWithValue("$at", acceptedAt.ToString("O"));
            command.Parameters.AddWithValue("$ledger", stakeLedgerEntryId);
            command.ExecuteNonQuery();
            transaction.Commit();
            return new(
                AcceptBetStatus.Accepted,
                new(
                    betId,
                    clientRequestId,
                    roundId,
                    tableId,
                    player.PlayerId,
                    player.PlayerName,
                    bet,
                    stake,
                    acceptedAt,
                    null,
                    stakeLedgerEntryId,
                    null));
        }
    }

    public RoundView CloseAndSettle(
        string tableId,
        IWinningNumberSource source,
        string? expectedRoundId = null)
    {
        lock (gate)
        {
            using var connection = Open();
            using var transaction = connection.BeginTransaction();
            var currentId = Scalar<string>(
                connection,
                transaction,
                "SELECT CurrentRoundId FROM Tables WHERE TableId=$value",
                tableId) ?? throw new KeyNotFoundException(tableId);
            if (expectedRoundId is not null && expectedRoundId != currentId)
            {
                var previous = GetRound(connection, expectedRoundId, transaction);
                if (previous is not null
                    && previous.TableId == tableId
                    && previous.Status == "settled")
                {
                    transaction.Commit();
                    return previous;
                }

                throw new InvalidOperationException("The requested round is not the table's open round.");
            }

            var current = GetRound(connection, currentId, transaction)!;
            if (current.Status == "settled")
            {
                transaction.Commit();
                return current;
            }

            var winningNumber = NextNumber(source);
            WriteScores(connection, transaction, current, winningNumber);

            var closedAt = clock.GetUtcNow();
            Execute(
                connection,
                transaction,
                """
                UPDATE Rounds SET Status='settled',ClosedAt=$at,WinningNumber=$number
                WHERE RoundId=$round
                """,
                ("$at", closedAt.ToString("O")),
                ("$number", winningNumber),
                ("$round", currentId));

            var nextRoundId = Guid.NewGuid().ToString("N");
            InsertPlaceBetsRound(connection, transaction, nextRoundId, tableId, closedAt);
            Execute(
                connection,
                transaction,
                "UPDATE Tables SET LastRoundId=$last,CurrentRoundId=$next WHERE TableId=$table",
                ("$last", currentId),
                ("$next", nextRoundId),
                ("$table", tableId));
            transaction.Commit();
            return GetRound(connection, currentId)!;
        }
    }

    public IReadOnlyList<PhaseChange> AdvanceDue(IWinningNumberSource source)
    {
        lock (gate)
        {
            using var connection = Open();
            var changes = new List<PhaseChange>();
            foreach (var (tableId, _) in TableCatalog)
            {
                using var transaction = connection.BeginTransaction();
                AdvanceTable(connection, transaction, tableId, source, changes);
                transaction.Commit();
            }

            return changes;
        }
    }

    public bool IsBettingOpen(RoundView round) => IsBettingOpen(round.Status, round.PhaseEndsAt);

    public IReadOnlyList<OutboxOrder> PendingOutbox(string roundId)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT EntryId,PlayerId,Amount,Type,RoundId,BetId
            FROM Outbox WHERE RoundId=$round AND DeliveredAt IS NULL ORDER BY EntryId
            """;
        command.Parameters.AddWithValue("$round", roundId);
        using var reader = command.ExecuteReader();
        var result = new List<OutboxOrder>();
        while (reader.Read())
        {
            result.Add(new(
                reader.GetString(0),
                reader.GetString(1),
                ReadInt32(reader, 2),
                reader.GetString(3),
                reader.GetString(4),
                reader.GetString(5)));
        }

        return result;
    }

    public IReadOnlyList<string> PendingSettlementRoundIds()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT RoundId FROM Rounds r
            WHERE Status IN ('settled','result') AND (
                LeaderboardReported=0 OR EXISTS(
                    SELECT 1 FROM Outbox o
                    WHERE o.RoundId=r.RoundId AND o.DeliveredAt IS NULL
                )
            )
            ORDER BY ClosedAt
            """;
        using var reader = command.ExecuteReader();
        var result = new List<string>();
        while (reader.Read())
        {
            result.Add(reader.GetString(0));
        }

        return result;
    }

    public void MarkOutboxDelivered(string entryId)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE Outbox SET DeliveredAt=$at WHERE EntryId=$entry";
        command.Parameters.AddWithValue("$at", DateTimeOffset.UtcNow.ToString("O"));
        command.Parameters.AddWithValue("$entry", entryId);
        command.ExecuteNonQuery();
    }

    public IReadOnlyList<object> LeaderboardResults(string roundId)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT PlayerId,PlayerName,SUM(ScoreDelta)
            FROM Bets WHERE RoundId=$round GROUP BY PlayerId,PlayerName
            """;
        command.Parameters.AddWithValue("$round", roundId);
        using var reader = command.ExecuteReader();
        var result = new List<object>();
        while (reader.Read())
        {
            result.Add(new
            {
                playerId = reader.GetString(0),
                playerName = reader.GetString(1),
                scoreDelta = ReadInt32(reader, 2)
            });
        }

        return result;
    }

    public void MarkLeaderboardReported(string roundId)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE Rounds SET LeaderboardReported=1 WHERE RoundId=$round";
        command.Parameters.AddWithValue("$round", roundId);
        command.ExecuteNonQuery();
    }

    public void RecordDecision(BetDecision decision)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO BetDecisions(RequestId,RoundId,PlayerId,Decision,LedgerEntryId,CreatedAt)
            VALUES($request,$round,$player,$decision,$ledger,$at)
            """;
        command.Parameters.AddWithValue("$request", decision.RequestId);
        command.Parameters.AddWithValue("$round", decision.RoundId ?? (object)DBNull.Value);
        command.Parameters.AddWithValue("$player", decision.PlayerId);
        command.Parameters.AddWithValue("$decision", decision.Decision);
        command.Parameters.AddWithValue("$ledger", decision.LedgerEntryId ?? (object)DBNull.Value);
        command.Parameters.AddWithValue("$at", decision.CreatedAt.ToString("O"));
        command.ExecuteNonQuery();
    }

    public object GetAlerts()
    {
        using var connection = Open();
        var repeated = ReadAlerts(
            connection,
            """
            SELECT RequestId,PlayerId,COUNT(*) FROM BetDecisions
            GROUP BY RequestId,PlayerId HAVING COUNT(*) >= 3
            """,
            "repeated-request");
        var rejected = ReadAlerts(
            connection,
            """
            SELECT PlayerId,PlayerId,COUNT(*) FROM BetDecisions WHERE Decision LIKE 'rejected%'
            GROUP BY PlayerId HAVING COUNT(*) >= 3
            """,
            "many-rejections");
        return new
        {
            generatedAt = DateTimeOffset.UtcNow,
            alerts = repeated.Concat(rejected).ToArray()
        };
    }

    public IReadOnlyList<(BetView Bet, RoundView Round)> History(string playerId)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT BetId, RoundId FROM Bets
            WHERE PlayerId=$player AND ScoreDelta IS NOT NULL
            ORDER BY AcceptedAt DESC, BetId DESC
            """;
        command.Parameters.AddWithValue("$player", playerId);
        using var reader = command.ExecuteReader();
        var rows = new List<(string BetId, string RoundId)>();
        while (reader.Read())
        {
            rows.Add((reader.GetString(0), reader.GetString(1)));
        }

        reader.Close();
        var rounds = new Dictionary<string, RoundView>();
        var history = new List<(BetView Bet, RoundView Round)>();
        foreach (var (betId, roundId) in rows)
        {
            if (!rounds.TryGetValue(roundId, out var round))
            {
                round = GetRound(connection, roundId)!;
                rounds[roundId] = round;
            }

            history.Add((round.Bets.First(bet => bet.BetId == betId), round));
        }

        return history;
    }

    private bool IsBettingOpen(string status, DateTimeOffset? phaseEndsAt)
    {
        var closesAt = status switch
        {
            "place-bets" => phaseEndsAt?.Add(durations.LastBets) ?? DateTimeOffset.MaxValue,
            "last-bets" => phaseEndsAt ?? DateTimeOffset.MaxValue,
            _ => (DateTimeOffset?)null
        };
        return closesAt is not null && clock.GetUtcNow() < closesAt.Value;
    }

    private void AdvanceTable(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string tableId,
        IWinningNumberSource source,
        List<PhaseChange> changes)
    {
        for (var step = 0; step < 8; step++)
        {
            var currentId = Scalar<string>(
                connection,
                transaction,
                "SELECT CurrentRoundId FROM Tables WHERE TableId=$value",
                tableId);
            if (currentId is null)
            {
                return;
            }

            var round = GetRound(connection, currentId, transaction)!;
            var now = clock.GetUtcNow();
            if (round.Status == "settled")
            {
                return;
            }

            if (round.PhaseEndsAt is null)
            {
                SetPhase(connection, transaction, currentId, round.Status, now);
                continue;
            }

            if (now < round.PhaseEndsAt.Value)
            {
                return;
            }

            var deadline = round.PhaseEndsAt.Value;
            switch (round.Status)
            {
                case "place-bets":
                    SetPhase(connection, transaction, currentId, "last-bets", deadline.Add(durations.LastBets));
                    changes.Add(new(tableId, currentId, "last-bets"));
                    break;
                case "last-bets":
                    SetPhase(
                        connection,
                        transaction,
                        currentId,
                        "rien-ne-va-plus",
                        deadline.Add(durations.RienNeVaPlus));
                    changes.Add(new(tableId, currentId, "rien-ne-va-plus"));
                    break;
                case "rien-ne-va-plus":
                    var drawn = round.WinningNumber ?? NextNumber(source);
                    SetPhase(
                        connection,
                        transaction,
                        currentId,
                        "spinning",
                        deadline.Add(durations.Spinning),
                        drawn);
                    changes.Add(new(tableId, currentId, "spinning"));
                    break;
                case "spinning":
                    var winningNumber = round.WinningNumber ?? NextNumber(source);
                    WriteScores(connection, transaction, round, winningNumber);
                    Execute(
                        connection,
                        transaction,
                        """
                        UPDATE Rounds
                        SET Status='result',ClosedAt=$at,WinningNumber=$number,PhaseEndsAt=$ends
                        WHERE RoundId=$round
                        """,
                        ("$at", deadline.ToString("O")),
                        ("$number", winningNumber),
                        ("$ends", deadline.Add(durations.Result).ToString("O")),
                        ("$round", currentId));
                    changes.Add(new(tableId, currentId, "result"));
                    break;
                case "result":
                    Execute(
                        connection,
                        transaction,
                        "UPDATE Rounds SET Status='settled' WHERE RoundId=$round",
                        ("$round", currentId));
                    var openedAt = deadline;
                    if (openedAt.Add(durations.PlaceBets) <= now)
                    {
                        openedAt = now;
                    }

                    var nextRoundId = Guid.NewGuid().ToString("N");
                    InsertPlaceBetsRound(connection, transaction, nextRoundId, tableId, openedAt);
                    Execute(
                        connection,
                        transaction,
                        "UPDATE Tables SET LastRoundId=$last,CurrentRoundId=$next WHERE TableId=$table",
                        ("$last", currentId),
                        ("$next", nextRoundId),
                        ("$table", tableId));
                    changes.Add(new(tableId, nextRoundId, "place-bets"));
                    return;
                default:
                    SetPhase(connection, transaction, currentId, "place-bets", now.Add(durations.PlaceBets));
                    changes.Add(new(tableId, currentId, "place-bets"));
                    return;
            }
        }
    }

    private void InsertPlaceBetsRound(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string roundId,
        string tableId,
        DateTimeOffset openedAt)
    {
        Execute(
            connection,
            transaction,
            """
            INSERT INTO Rounds(RoundId,TableId,Status,OpenedAt,RulesVersion,PhaseEndsAt)
            VALUES($round,$table,'place-bets',$at,$rules,$ends)
            """,
            ("$round", roundId),
            ("$table", tableId),
            ("$at", openedAt.ToString("O")),
            ("$rules", BettingRules.RulesVersion),
            ("$ends", openedAt.Add(durations.PlaceBets).ToString("O")));
    }

    private static void WriteScores(
        SqliteConnection connection,
        SqliteTransaction transaction,
        RoundView current,
        int winningNumber)
    {
        foreach (var bet in current.Bets)
        {
            var scoreDelta = BettingRules.ScoreDelta(bet.Bet, bet.Stake, winningNumber);
            var payoutEntryId = scoreDelta > 0 ? $"payout:{bet.BetId}" : null;
            Execute(
                connection,
                transaction,
                "UPDATE Bets SET ScoreDelta=$score,PayoutLedgerEntryId=$payout WHERE BetId=$bet",
                ("$score", scoreDelta),
                ("$payout", payoutEntryId),
                ("$bet", bet.BetId));
            if (payoutEntryId is not null)
            {
                var credit = bet.Stake + BettingRules.Payout(bet.Bet, bet.Stake);
                Execute(
                    connection,
                    transaction,
                    """
                    INSERT OR IGNORE INTO Outbox(EntryId,PlayerId,Amount,Type,RoundId,BetId)
                    VALUES($entry,$player,$amount,'payout',$round,$bet)
                    """,
                    ("$entry", payoutEntryId),
                    ("$player", bet.PlayerId),
                    ("$amount", credit),
                    ("$round", current.RoundId),
                    ("$bet", bet.BetId));
            }
        }
    }

    private static int NextNumber(IWinningNumberSource source)
    {
        var winningNumber = source.Next();
        if (winningNumber is < 0 or > 36)
        {
            throw new InvalidOperationException("Winning number must be from 0 to 36.");
        }

        return winningNumber;
    }

    private static void SetPhase(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string roundId,
        string status,
        DateTimeOffset phaseEndsAt,
        int? winningNumber = null)
    {
        if (winningNumber is null)
        {
            Execute(
                connection,
                transaction,
                "UPDATE Rounds SET Status=$status,PhaseEndsAt=$ends WHERE RoundId=$round",
                ("$status", status),
                ("$ends", phaseEndsAt.ToString("O")),
                ("$round", roundId));
            return;
        }

        Execute(
            connection,
            transaction,
            """
            UPDATE Rounds
            SET Status=$status,PhaseEndsAt=$ends,WinningNumber=$number
            WHERE RoundId=$round
            """,
            ("$status", status),
            ("$ends", phaseEndsAt.ToString("O")),
            ("$number", winningNumber.Value),
            ("$round", roundId));
    }

    private static void EnsureColumn(
        SqliteConnection connection,
        string table,
        string column,
        string definition)
    {
        using var info = connection.CreateCommand();
        info.CommandText = $"PRAGMA table_info({table})";
        using var reader = info.ExecuteReader();
        while (reader.Read())
        {
            if (string.Equals(reader.GetString(1), column, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
        }

        reader.Close();
        using var alter = connection.CreateCommand();
        alter.CommandText = $"ALTER TABLE {table} ADD COLUMN {column} {definition}";
        alter.ExecuteNonQuery();
    }

    private static string BuildConnectionString(
        IConfiguration configuration,
        IWebHostEnvironment environment)
    {
        var configured = configuration["Game:DatabasePath"];
        var path = string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(environment.ContentRootPath, "App_Data", "roulette.db")
            : Path.GetFullPath(configured);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return new SqliteConnectionStringBuilder { DataSource = path, ForeignKeys = true }.ToString();
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(connectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA journal_mode=WAL; PRAGMA busy_timeout=5000;";
        command.ExecuteNonQuery();
        return connection;
    }

    private void StaggerCurrentRounds(SqliteConnection connection)
    {
        if (durations.TableStartDelay <= TimeSpan.Zero)
        {
            return;
        }

        using var transaction = connection.BeginTransaction();
        DateTimeOffset? anchorEnds = null;
        for (var index = 0; index < TableCatalog.Length; index++)
        {
            var (roundId, ends) = CurrentPhaseEnds(connection, transaction, TableCatalog[index].Id);
            if (index == 0)
            {
                anchorEnds = ends;
                continue;
            }

            if (anchorEnds is null || ends is null || roundId is null)
            {
                continue;
            }

            var desired = durations.TableStartDelay * index;
            var delta = ends.Value - anchorEnds.Value;
            if ((delta - desired).Duration() < TimeSpan.FromSeconds(1)
                || delta.Duration() >= TimeSpan.FromSeconds(1))
            {
                continue;
            }

            Execute(
                connection,
                transaction,
                "UPDATE Rounds SET PhaseEndsAt=$ends WHERE RoundId=$round",
                ("$ends", anchorEnds.Value.Add(desired).ToString("O")),
                ("$round", roundId));
        }

        transaction.Commit();
    }

    private static (string? RoundId, DateTimeOffset? Ends) CurrentPhaseEnds(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string tableId)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            SELECT r.RoundId, r.PhaseEndsAt
            FROM Tables t JOIN Rounds r ON r.RoundId=t.CurrentRoundId
            WHERE t.TableId=$table
            """;
        command.Parameters.AddWithValue("$table", tableId);
        using var reader = command.ExecuteReader();
        if (!reader.Read())
        {
            return (null, null);
        }

        return (
            reader.GetString(0),
            reader.IsDBNull(1) ? null : DateTimeOffset.Parse(reader.GetString(1)));
    }

    private void EnsureTable(
        SqliteConnection connection,
        string tableId,
        string name,
        DateTimeOffset openedAt)
    {
        using var transaction = connection.BeginTransaction();
        using var exists = connection.CreateCommand();
        exists.Transaction = transaction;
        exists.CommandText = "SELECT CurrentRoundId FROM Tables WHERE TableId=$table";
        exists.Parameters.AddWithValue("$table", tableId);
        if (exists.ExecuteScalar() is null)
        {
            var roundId = Guid.NewGuid().ToString("N");
            InsertPlaceBetsRound(connection, transaction, roundId, tableId, openedAt);
            Execute(
                connection,
                transaction,
                "INSERT INTO Tables(TableId,Name,CurrentRoundId) VALUES($table,$name,$round)",
                ("$table", tableId),
                ("$name", name),
                ("$round", roundId));
        }

        transaction.Commit();
    }

    private static RoundView? GetRound(
        SqliteConnection connection,
        string roundId,
        SqliteTransaction? transaction = null)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            SELECT RoundId,TableId,Status,OpenedAt,ClosedAt,WinningNumber,RulesVersion,LeaderboardReported,PhaseEndsAt
            FROM Rounds WHERE RoundId=$round
            """;
        command.Parameters.AddWithValue("$round", roundId);
        using var reader = command.ExecuteReader();
        if (!reader.Read())
        {
            return null;
        }

        var view = new RoundView(
            reader.GetString(0),
            reader.GetString(1),
            reader.GetString(2),
            DateTimeOffset.Parse(reader.GetString(3)),
            reader.IsDBNull(4) ? null : DateTimeOffset.Parse(reader.GetString(4)),
            reader.IsDBNull(5) ? null : ReadInt32(reader, 5),
            reader.GetString(6),
            [],
            ReadInt32(reader, 7) != 0,
            reader.IsDBNull(8) ? null : DateTimeOffset.Parse(reader.GetString(8)));
        reader.Close();
        return view with { Bets = ReadBets(connection, roundId, transaction) };
    }

    private static IReadOnlyList<BetView> ReadBets(
        SqliteConnection connection,
        string roundId,
        SqliteTransaction? transaction)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            SELECT BetId,ClientRequestId,RoundId,TableId,PlayerId,PlayerName,Bet,Stake,AcceptedAt,
                   ScoreDelta,StakeLedgerEntryId,PayoutLedgerEntryId
            FROM Bets WHERE RoundId=$round ORDER BY AcceptedAt,BetId
            """;
        command.Parameters.AddWithValue("$round", roundId);
        using var reader = command.ExecuteReader();
        var result = new List<BetView>();
        while (reader.Read())
        {
            result.Add(ReadBet(reader));
        }

        return result;
    }

    private static BetView? FindBet(
        SqliteConnection connection,
        string playerId,
        string requestId,
        SqliteTransaction? transaction = null)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            SELECT BetId,ClientRequestId,RoundId,TableId,PlayerId,PlayerName,Bet,Stake,AcceptedAt,
                   ScoreDelta,StakeLedgerEntryId,PayoutLedgerEntryId
            FROM Bets WHERE PlayerId=$player AND ClientRequestId=$request
            """;
        command.Parameters.AddWithValue("$player", playerId);
        command.Parameters.AddWithValue("$request", requestId);
        using var reader = command.ExecuteReader();
        return reader.Read() ? ReadBet(reader) : null;
    }

    private static BetView ReadBet(SqliteDataReader reader) =>
        new(
            reader.GetString(0),
            reader.GetString(1),
            reader.GetString(2),
            reader.GetString(3),
            reader.GetString(4),
            reader.GetString(5),
            reader.GetString(6),
            ReadInt32(reader, 7),
            DateTimeOffset.Parse(reader.GetString(8)),
            reader.IsDBNull(9) ? null : ReadInt32(reader, 9),
            reader.GetString(10),
            reader.IsDBNull(11) ? null : reader.GetString(11));

    private static int ReadInt32(SqliteDataReader reader, int ordinal) =>
        Convert.ToInt32(reader.GetValue(ordinal), System.Globalization.CultureInfo.InvariantCulture);

    private static T? Scalar<T>(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string sql,
        object value)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        command.Parameters.AddWithValue("$value", value);
        var result = command.ExecuteScalar();
        return result is null or DBNull ? default : (T)result;
    }

    private static void Execute(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string sql,
        params (string Name, object? Value)[] parameters)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        command.ExecuteNonQuery();
    }

    private static IReadOnlyList<object> ReadAlerts(
        SqliteConnection connection,
        string sql,
        string type)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        var result = new List<object>();
        while (reader.Read())
        {
            result.Add(new
            {
                type,
                reference = reader.GetString(0),
                playerId = reader.GetString(1),
                count = ReadInt32(reader, 2)
            });
        }

        return result;
    }
}

public enum AcceptBetStatus
{
    Accepted,
    Duplicate,
    TableMissing,
    RoundClosed
}

public sealed record AcceptBetResult(AcceptBetStatus Status, BetView? Bet);
public sealed record OutboxOrder(
    string EntryId,
    string PlayerId,
    int Amount,
    string Type,
    string RoundId,
    string BetId);
public readonly record struct PhaseChange(string TableId, string RoundId, string Phase);
