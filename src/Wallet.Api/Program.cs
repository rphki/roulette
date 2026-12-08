using Microsoft.Data.Sqlite;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddHealthChecks();
builder.Services.AddSingleton<WalletStore>();

var app = builder.Build();
app.Services.GetRequiredService<WalletStore>().Initialize();

app.MapHealthChecks("/health");

app.MapPost("/api/accounts/ensure", (EnsureAccountRequest request, WalletStore store) =>
    Results.Ok(store.EnsureAccount(request.PlayerId, request.PlayerName)));

app.MapGet("/api/accounts/{playerId}/balance", (string playerId, WalletStore store) =>
    Results.Ok(store.GetBalance(playerId)));

app.MapGet("/api/accounts/{playerId}/ledger", (string playerId, WalletStore store) =>
    Results.Ok(store.GetLedger(playerId)));

app.MapGet("/api/ledger", (string? entryIds, WalletStore store) =>
    Results.Ok(store.GetEntries(entryIds?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        ?? [])));

app.MapPost("/api/accounts/{playerId}/topup", (string playerId, WalletStore store) =>
    Results.Ok(store.TopUp(playerId)));

app.MapPost("/api/reservations", (ReservationRequest request, WalletStore store) =>
{
    var result = store.Reserve(request);
    return result.Status switch
    {
        ReservationStatus.InsufficientFunds => Results.Conflict(result),
        ReservationStatus.AccountMissing => Results.NotFound(result),
        _ => Results.Ok(result)
    };
});

app.MapGet("/api/reservations/{betId}", (string betId, WalletStore store) =>
    store.GetReservation(betId) is { } result ? Results.Ok(result) : Results.NotFound());

app.MapPost("/api/reservations/{betId}/release", (string betId, WalletStore store) =>
    store.Release(betId) is { } result ? Results.Ok(result) : Results.NotFound());

app.MapPost("/api/ledger", (LedgerOrder request, WalletStore store) =>
    Results.Ok(store.Book(request)));

app.Run();

public sealed class WalletApiMarker;
public sealed record EnsureAccountRequest(string PlayerId, string PlayerName);
public sealed record ReservationRequest(string BetId, string PlayerId, int Amount, string? RoundId);
public sealed record LedgerOrder(
    string EntryId,
    string PlayerId,
    int Amount,
    string Type,
    string? RoundId,
    string? BetId);
public sealed record BalanceResponse(string PlayerId, int Balance);
public sealed record LedgerEntry(
    string EntryId,
    string PlayerId,
    int Amount,
    string Type,
    string? RoundId,
    string? BetId,
    DateTimeOffset CreatedAt);
public sealed record ReservationResponse(
    string BetId,
    string PlayerId,
    int Amount,
    ReservationStatus Status,
    string LedgerEntryId,
    int Balance);

public enum ReservationStatus
{
    Reserved,
    Released,
    InsufficientFunds,
    AccountMissing
}

public sealed class WalletStore(IConfiguration configuration, IWebHostEnvironment environment)
{
    private readonly string connectionString = BuildConnectionString(configuration, environment);
    private readonly object gate = new();

    public void Initialize()
    {
        SQLitePCL.raw.SetProvider(new SQLitePCL.SQLite3Provider_sqlite3());
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            """
            CREATE TABLE IF NOT EXISTS Accounts(
                PlayerId TEXT PRIMARY KEY,
                PlayerName TEXT NOT NULL,
                CreatedAt TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS Ledger(
                EntryId TEXT PRIMARY KEY,
                PlayerId TEXT NOT NULL,
                Amount INTEGER NOT NULL,
                Type TEXT NOT NULL,
                RoundId TEXT NULL,
                BetId TEXT NULL,
                CreatedAt TEXT NOT NULL,
                FOREIGN KEY(PlayerId) REFERENCES Accounts(PlayerId)
            );
            CREATE TABLE IF NOT EXISTS Reservations(
                BetId TEXT PRIMARY KEY,
                PlayerId TEXT NOT NULL,
                Amount INTEGER NOT NULL,
                Status TEXT NOT NULL,
                LedgerEntryId TEXT NOT NULL,
                RoundId TEXT NULL,
                CreatedAt TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS IX_Ledger_PlayerId ON Ledger(PlayerId);
            CREATE INDEX IF NOT EXISTS IX_Ledger_BetId ON Ledger(BetId);
            """;
        command.ExecuteNonQuery();
    }

    public BalanceResponse EnsureAccount(string playerId, string playerName)
    {
        lock (gate)
        {
            using var connection = Open();
            using var transaction = connection.BeginTransaction();
            Execute(
                connection,
                transaction,
                "INSERT OR IGNORE INTO Accounts(PlayerId, PlayerName, CreatedAt) VALUES($id,$name,$at)",
                ("$id", playerId),
                ("$name", playerName),
                ("$at", DateTimeOffset.UtcNow.ToString("O")));
            Execute(
                connection,
                transaction,
                """
                INSERT OR IGNORE INTO Ledger(EntryId,PlayerId,Amount,Type,CreatedAt)
                VALUES($entry,$player,100,'starting-balance',$at)
                """,
                ("$entry", $"starting:{playerId}"),
                ("$player", playerId),
                ("$at", DateTimeOffset.UtcNow.ToString("O")));
            transaction.Commit();
            return GetBalance(connection, playerId);
        }
    }

    public BalanceResponse GetBalance(string playerId)
    {
        using var connection = Open();
        return GetBalance(connection, playerId);
    }

    public IReadOnlyList<LedgerEntry> GetLedger(string playerId)
    {
        using var connection = Open();
        return ReadLedger(connection, "WHERE PlayerId=$value", playerId);
    }

    public IReadOnlyList<LedgerEntry> GetEntries(IReadOnlyCollection<string> entryIds)
    {
        if (entryIds.Count == 0)
        {
            return [];
        }

        using var connection = Open();
        var result = new List<LedgerEntry>();
        foreach (var id in entryIds.Distinct(StringComparer.Ordinal))
        {
            result.AddRange(ReadLedger(connection, "WHERE EntryId=$value", id));
        }

        return result;
    }

    public BalanceResponse TopUp(string playerId)
    {
        var order = new LedgerOrder(
            $"topup:{playerId}:{Guid.NewGuid():N}",
            playerId,
            50,
            "top-up",
            null,
            null);
        Book(order);
        return GetBalance(playerId);
    }

    public ReservationResponse Reserve(ReservationRequest request)
    {
        if (request.Amount <= 0)
        {
            return new(
                request.BetId,
                request.PlayerId,
                request.Amount,
                ReservationStatus.InsufficientFunds,
                $"stake:{request.BetId}",
                0);
        }

        lock (gate)
        {
            using var connection = Open();
            using var transaction = connection.BeginTransaction();
            var existing = GetReservation(connection, transaction, request.BetId);
            if (existing is not null)
            {
                transaction.Commit();
                return existing with { Balance = GetBalance(connection, existing.PlayerId).Balance };
            }

            if (!AccountExists(connection, transaction, request.PlayerId))
            {
                transaction.Rollback();
                return new(
                    request.BetId,
                    request.PlayerId,
                    request.Amount,
                    ReservationStatus.AccountMissing,
                    $"stake:{request.BetId}",
                    0);
            }

            var balance = GetBalance(connection, request.PlayerId).Balance;
            if (balance < request.Amount)
            {
                transaction.Rollback();
                return new(
                    request.BetId,
                    request.PlayerId,
                    request.Amount,
                    ReservationStatus.InsufficientFunds,
                    $"stake:{request.BetId}",
                    balance);
            }

            var now = DateTimeOffset.UtcNow.ToString("O");
            var entryId = $"stake:{request.BetId}";
            Execute(
                connection,
                transaction,
                """
                INSERT INTO Reservations(BetId,PlayerId,Amount,Status,LedgerEntryId,RoundId,CreatedAt)
                VALUES($bet,$player,$amount,'Reserved',$entry,$round,$at)
                """,
                ("$bet", request.BetId),
                ("$player", request.PlayerId),
                ("$amount", request.Amount),
                ("$entry", entryId),
                ("$round", request.RoundId),
                ("$at", now));
            InsertLedger(
                connection,
                transaction,
                new(entryId, request.PlayerId, -request.Amount, "stake", request.RoundId, request.BetId));
            transaction.Commit();
            return new(
                request.BetId,
                request.PlayerId,
                request.Amount,
                ReservationStatus.Reserved,
                entryId,
                balance - request.Amount);
        }
    }

    public ReservationResponse? GetReservation(string betId)
    {
        using var connection = Open();
        var result = GetReservation(connection, null, betId);
        return result is null ? null : result with { Balance = GetBalance(connection, result.PlayerId).Balance };
    }

    public ReservationResponse? Release(string betId)
    {
        lock (gate)
        {
            using var connection = Open();
            using var transaction = connection.BeginTransaction();
            var reservation = GetReservation(connection, transaction, betId);
            if (reservation is null)
            {
                return null;
            }

            if (reservation.Status == ReservationStatus.Reserved)
            {
                Execute(
                    connection,
                    transaction,
                    "UPDATE Reservations SET Status='Released' WHERE BetId=$bet",
                    ("$bet", betId));
                InsertLedger(
                    connection,
                    transaction,
                    new(
                        $"release:{betId}",
                        reservation.PlayerId,
                        reservation.Amount,
                        "reservation-release",
                        null,
                        betId));
            }

            transaction.Commit();
            return reservation with
            {
                Status = ReservationStatus.Released,
                Balance = GetBalance(connection, reservation.PlayerId).Balance
            };
        }
    }

    public LedgerEntry Book(LedgerOrder order)
    {
        lock (gate)
        {
            using var connection = Open();
            using var transaction = connection.BeginTransaction();
            if (!AccountExists(connection, transaction, order.PlayerId))
            {
                throw new InvalidOperationException($"Account '{order.PlayerId}' does not exist.");
            }

            InsertLedger(connection, transaction, order);
            transaction.Commit();
            return GetEntries([order.EntryId]).Single();
        }
    }

    private static string BuildConnectionString(
        IConfiguration configuration,
        IWebHostEnvironment environment)
    {
        var configured = configuration["Wallet:DatabasePath"];
        var path = string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(environment.ContentRootPath, "App_Data", "wallet.db")
            : Path.GetFullPath(configured);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return new SqliteConnectionStringBuilder { DataSource = path, ForeignKeys = true }.ToString();
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(connectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA busy_timeout=5000;";
        command.ExecuteNonQuery();
        return connection;
    }

    private static BalanceResponse GetBalance(SqliteConnection connection, string playerId)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COALESCE(SUM(Amount),0) FROM Ledger WHERE PlayerId=$player";
        command.Parameters.AddWithValue("$player", playerId);
        return new(playerId, Convert.ToInt32(command.ExecuteScalar()));
    }

    private static bool AccountExists(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string playerId)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT COUNT(*) FROM Accounts WHERE PlayerId=$player";
        command.Parameters.AddWithValue("$player", playerId);
        return Convert.ToInt32(command.ExecuteScalar()) == 1;
    }

    private static ReservationResponse? GetReservation(
        SqliteConnection connection,
        SqliteTransaction? transaction,
        string betId)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            "SELECT BetId,PlayerId,Amount,Status,LedgerEntryId FROM Reservations WHERE BetId=$bet";
        command.Parameters.AddWithValue("$bet", betId);
        using var reader = command.ExecuteReader();
        if (!reader.Read())
        {
            return null;
        }

        return new(
            reader.GetString(0),
            reader.GetString(1),
            reader.GetInt32(2),
            Enum.Parse<ReservationStatus>(reader.GetString(3)),
            reader.GetString(4),
            0);
    }

    private static void InsertLedger(
        SqliteConnection connection,
        SqliteTransaction transaction,
        LedgerOrder order)
    {
        Execute(
            connection,
            transaction,
            """
            INSERT OR IGNORE INTO Ledger(EntryId,PlayerId,Amount,Type,RoundId,BetId,CreatedAt)
            VALUES($entry,$player,$amount,$type,$round,$bet,$at)
            """,
            ("$entry", order.EntryId),
            ("$player", order.PlayerId),
            ("$amount", order.Amount),
            ("$type", order.Type),
            ("$round", order.RoundId),
            ("$bet", order.BetId),
            ("$at", DateTimeOffset.UtcNow.ToString("O")));
    }

    private static IReadOnlyList<LedgerEntry> ReadLedger(
        SqliteConnection connection,
        string filter,
        string value)
    {
        using var command = connection.CreateCommand();
        command.CommandText =
            $"""
             SELECT EntryId,PlayerId,Amount,Type,RoundId,BetId,CreatedAt
             FROM Ledger {filter} ORDER BY CreatedAt,EntryId
             """;
        command.Parameters.AddWithValue("$value", value);
        using var reader = command.ExecuteReader();
        var entries = new List<LedgerEntry>();
        while (reader.Read())
        {
            entries.Add(new(
                reader.GetString(0),
                reader.GetString(1),
                reader.GetInt32(2),
                reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetString(4),
                reader.IsDBNull(5) ? null : reader.GetString(5),
                DateTimeOffset.Parse(reader.GetString(6))));
        }

        return entries;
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
}

public partial class Program;
