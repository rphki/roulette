# Roulette

A small roulette game with play money. Two local ASP.NET Core processes: the game and a separate leaderboard.

Behavior and acceptance are in `SPEC.md`. Project layout is in `ARCHITECTURE.md`.

## Prerequisites

.NET 10 SDK. In this folder, `dotnet --version` must print a 10.0 version.

## Run

From the solution root:

```text
dotnet restore
dotnet test
```

Terminal 1:

```text
dotnet run --project src/Leaderboard.Api --no-launch-profile -- --urls http://localhost:5102
```

Terminal 2:

```text
dotnet run --project src/Game.Api --no-launch-profile -- --urls http://localhost:5101
```

Open `http://localhost:5101`. Stop each service with `Ctrl+C`.
