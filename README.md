# Roulette

A small roulette game with play money. Separate local ASP.NET Core processes for game, leaderboard, identity and wallet.

Behavior and acceptance are in `SPEC.md`. Project layout is in `ARCHITECTURE.md`.

## Prerequisites

.NET 10 SDK. In this folder, `dotnet --version` must print a 10.0 version.

## Run

From the solution root:

```text
dotnet restore
dotnet test
```

Checks for every change (`ci/check.sh`, needs `jq` and `semgrep` for the full run):

```text
ci/check.sh fast
ci/check.sh
git config core.hooksPath .githooks
```

The last line turns on the pre-commit hook once per clone.

Start all four APIs (four terminals or Workbench “Start all”):

```text
dotnet run --project src/Leaderboard.Api --no-launch-profile -- --urls http://localhost:5102
dotnet run --project src/Identity.Api --no-launch-profile -- --urls http://localhost:5103
dotnet run --project src/Wallet.Api --no-launch-profile -- --urls http://localhost:5104
dotnet run --project src/Game.Api --no-launch-profile -- --urls http://localhost:5101
```

Open `http://localhost:5101`. Log in with `alice` / `password` (or `bob` / `password`).

Optional NPC workers:

```text
dotnet run --project src/Npc.Worker -- --Npc:GameUrl=http://localhost:5101 --Npc:Name=cautious --Npc:Count=2 --Npc:Strategy=cautious --Npc:Table=classic
```

Stop each process with `Ctrl+C`.

## Checks on GitHub

The `checks` workflow builds and checks the repo on Linux and Windows. It never
runs on a push. Start it in the Actions tab with "Run workflow" or with
`gh workflow run checks.yml`. It also runs when a release is published.
