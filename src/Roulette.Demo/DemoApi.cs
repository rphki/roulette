using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Roulette.Demo;

/// <summary>
/// Answers the Game.Api routes that the page calls, without a server. The token carries no
/// secret. It only tells whether the visitor plays or watches.
/// </summary>
public sealed class DemoApi(DemoGame game)
{
    private const string Token = "demo";
    private const string TablePrefix = "/api/tables/";
    private const string BetSuffix = "/bets";

    public DemoResponse Handle(string method, string path, string? authorization, string? body)
    {
        game.Advance();
        var signedIn = authorization == $"Bearer {Token}";
        try
        {
            return (method, path) switch
            {
                ("POST", "/api/auth/login") => Login(body),
                ("POST", "/api/auth/logout") => new(204, string.Empty),
                ("GET", "/api/tables") => Ok(game.Tables(), DemoJson.Default.IReadOnlyListDemoTableSummary),
                ("GET", "/api/leaderboard") => Ok(game.Leaderboard(), DemoJson.Default.IReadOnlyListDemoScore),
                ("GET", _) when path.StartsWith(TablePrefix, StringComparison.Ordinal) =>
                    game.GetTable(path[TablePrefix.Length..], signedIn) is { } state
                        ? Ok(state, DemoJson.Default.DemoTableState)
                        : Error(404, "Table not found.", "table-missing"),
                _ when !signedIn => Error(401, "Enter your name to play.", "name-needed"),
                ("GET", "/api/me") => Ok(game.Player, DemoJson.Default.DemoPlayer),
                ("GET", "/api/history") => Ok(game.History(), DemoJson.Default.IReadOnlyListDemoHistoryItem),
                ("POST", "/api/wallet/topup") =>
                    Ok(new(DemoGame.PlayerId, game.TopUp()), DemoJson.Default.DemoBalance),
                ("POST", _) when path.StartsWith(TablePrefix, StringComparison.Ordinal)
                    && path.EndsWith(BetSuffix, StringComparison.Ordinal)
                    && path.Length > TablePrefix.Length + BetSuffix.Length =>
                    PlaceBet(path[TablePrefix.Length..^BetSuffix.Length], body),
                _ => Error(404, "Not found.")
            };
        }
        catch (JsonException)
        {
            return Error(400, "Invalid request.");
        }
    }

    private DemoResponse Login(string? body)
    {
        var login = Read(body, DemoJson.Default.DemoLogin);
        return game.TryRename(login?.Username)
            ? Ok(new(Token, DemoGame.PlayerId, game.Player.PlayerName), DemoJson.Default.DemoSession)
            : Error(400, $"Use a name with 1 to {DemoGame.MaxNameLength} characters.", "invalid-name");
    }

    private DemoResponse PlaceBet(string tableId, string? body)
    {
        var request = Read(body, DemoJson.Default.DemoBetRequest) ?? new(null, null, 0);
        var (status, bet) = game.PlaceBet(tableId, request);
        return status switch
        {
            DemoBetStatus.Accepted => Ok(bet!, DemoJson.Default.DemoBet) with { Status = 201 },
            DemoBetStatus.Duplicate => Ok(bet!, DemoJson.Default.DemoBet),
            DemoBetStatus.TableMissing => Error(404, "Table not found.", "table-missing"),
            DemoBetStatus.RoundClosed => Error(409, "Round is closed.", "round-closed"),
            DemoBetStatus.InsufficientBalance => Error(409, "Insufficient balance.", "insufficient-balance"),
            _ => Error(400, "Use a request ID, a valid bet, and a stake from 1 to 10.", "invalid-bet")
        };
    }

    private static T? Read<T>(string? body, JsonTypeInfo<T> type) =>
        string.IsNullOrEmpty(body) ? default : JsonSerializer.Deserialize(body, type);

    private static DemoResponse Ok<T>(T value, JsonTypeInfo<T> type) =>
        new(200, JsonSerializer.Serialize(value, type));

    private static DemoResponse Error(int status, string message, string? code = null) =>
        new(status, JsonSerializer.Serialize(new(code, message), DemoJson.Default.DemoError));
}
