using System.Collections.Concurrent;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddHealthChecks();
builder.Services.AddSingleton<LeaderboardStore>();

var app = builder.Build();
app.MapHealthChecks("/health");

app.MapPost("/api/results", (LeaderboardReport report, LeaderboardStore store) =>
{
    var accepted = store.Add(report);
    return Results.Ok(new { accepted, duplicate = !accepted });
});

app.MapGet("/api/leaderboard", (LeaderboardStore store) => Results.Ok(store.Get()));

app.Run();

public sealed class LeaderboardApiMarker;
public sealed record LeaderboardResult(string? PlayerId, string PlayerName, int ScoreDelta);
public sealed record LeaderboardReport(
    string RoundId,
    string? PlayerId,
    string? PlayerName,
    int? ScoreDelta,
    IReadOnlyList<LeaderboardResult>? Results);
public sealed record LeaderboardRow(string? PlayerId, string PlayerName, int Score);

public sealed class LeaderboardStore
{
    private readonly ConcurrentDictionary<string, IReadOnlyList<LeaderboardResult>> rounds = new();

    public bool Add(LeaderboardReport report)
    {
        var results = report.Results
            ?? (report.PlayerName is not null && report.ScoreDelta is not null
                ? [new(report.PlayerId, report.PlayerName.Trim(), report.ScoreDelta.Value)]
                : []);
        return rounds.TryAdd(report.RoundId, results);
    }

    public IReadOnlyList<LeaderboardRow> Get()
    {
        return rounds.Values
            .SelectMany(static value => value)
            .GroupBy(
                static value => value.PlayerId ?? value.PlayerName.Trim(),
                StringComparer.OrdinalIgnoreCase)
            .Select(static group =>
                new LeaderboardRow(
                    group.First().PlayerId,
                    group.First().PlayerName.Trim(),
                    group.Sum(value => value.ScoreDelta)))
            .OrderByDescending(static row => row.Score)
            .ThenBy(static row => row.PlayerName, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}

public partial class Program;
