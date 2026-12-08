using System.Collections.Concurrent;
using System.Security.Cryptography;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddHealthChecks();
builder.Services.AddSingleton<IdentityStore>();

var app = builder.Build();

app.MapHealthChecks("/health");

app.MapPost("/api/login", (LoginRequest request, IdentityStore store) =>
{
    if (!store.TryLogin(request.Username, request.Password, out var session))
    {
        return Results.Unauthorized();
    }

    return Results.Ok(session);
});

app.MapPost("/api/sessions", (LoginRequest request, IdentityStore store) =>
{
    return store.TryLogin(request.Username, request.Password, out var session)
        ? Results.Ok(session)
        : Results.Unauthorized();
});

app.MapGet("/api/session", (HttpRequest request, IdentityStore store) =>
    GetSession(request, store));
app.MapGet("/api/sessions/current", (HttpRequest request, IdentityStore store) =>
    GetSession(request, store));

app.MapPost("/api/logout", (HttpRequest request, IdentityStore store) =>
{
    var token = BearerToken(request);
    if (token is not null)
    {
        store.Logout(token);
    }

    return Results.NoContent();
});

app.Run();

static IResult GetSession(HttpRequest request, IdentityStore store)
{
    var token = BearerToken(request);
    return token is not null && store.TryGetSession(token, out var session)
        ? Results.Ok(session)
        : Results.Unauthorized();
}

static string? BearerToken(HttpRequest request)
{
    var value = request.Headers.Authorization.ToString();
    return value.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
        ? value["Bearer ".Length..].Trim()
        : null;
}

public sealed class IdentityApiMarker;
public sealed record LoginRequest(string Username, string Password);
public sealed record IdentitySession(string Token, string PlayerId, string PlayerName, DateTimeOffset ExpiresAt);

public sealed class IdentityStore
{
    private static readonly IReadOnlyDictionary<string, Account> Accounts =
        new Dictionary<string, Account>(StringComparer.OrdinalIgnoreCase)
        {
            ["alice"] = new("player-alice", "alice", "password"),
            ["bob"] = new("player-bob", "bob", "password"),
            ["cautious-1"] = new("npc-cautious-1", "cautious-1", "password"),
            ["cautious-2"] = new("npc-cautious-2", "cautious-2", "password"),
            ["cautious-3"] = new("npc-cautious-3", "cautious-3", "password"),
            ["bold-1"] = new("npc-bold-1", "bold-1", "password"),
            ["bold-2"] = new("npc-bold-2", "bold-2", "password"),
            ["bold-3"] = new("npc-bold-3", "bold-3", "password")
        };

    private readonly ConcurrentDictionary<string, IdentitySession> sessions = new();

    public bool TryLogin(string username, string password, out IdentitySession session)
    {
        session = default!;
        if (!Accounts.TryGetValue(username.Trim(), out var account)
            || !CryptographicOperations.FixedTimeEquals(
                System.Text.Encoding.UTF8.GetBytes(account.Password),
                System.Text.Encoding.UTF8.GetBytes(password)))
        {
            return false;
        }

        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        session = new IdentitySession(
            token,
            account.Id,
            account.Name,
            DateTimeOffset.UtcNow.AddHours(12));
        sessions[token] = session;
        return true;
    }

    public bool TryGetSession(string token, out IdentitySession session)
    {
        if (sessions.TryGetValue(token, out session!)
            && session.ExpiresAt > DateTimeOffset.UtcNow)
        {
            return true;
        }

        sessions.TryRemove(token, out _);
        session = default!;
        return false;
    }

    public void Logout(string token) => sessions.TryRemove(token, out _);

    private sealed record Account(string Id, string Name, string Password);
}

public partial class Program;
