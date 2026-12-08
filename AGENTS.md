# Agent instructions · Roulette

Read `SPEC.md` for behavior and acceptance. Read `ARCHITECTURE.md` before changing service boundaries, ports or data storage.

## Stack

- .NET 10 SDK from `global.json` (`rollForward`: `latestFeature`)
- ASP.NET Core, C#, SQLite in `Game.Api`
- Do not raise the SDK to .NET 11

## Commands

```text
dotnet --version
dotnet restore
dotnet test
dotnet format --verify-no-changes
```

Run one test filter when that is enough:

```text
dotnet test --filter FullyQualifiedName~NameOfTest
```

Start services from the solution root:

```text
dotnet run --project src/Leaderboard.Api --no-launch-profile -- --urls http://localhost:5102
dotnet run --project src/Game.Api --no-launch-profile -- --urls http://localhost:5101
```

## Boundaries

- `Game.Api` and `Leaderboard.Api` do not reference each other as projects.
- They do not share a database. The leaderboard stays in memory.
- The browser calls only `Game.Api`. That service forwards leaderboard requests.
- Use the ports in `ARCHITECTURE.md`.
- Test payout rules with a fixed winning number, not with live randomness.
- Do not commit files under `src/Game.Api/App_Data/`.

## After a change

```text
dotnet test
dotnet format --verify-no-changes
```
