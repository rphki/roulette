# Roulette · Specification

What the game does today. The first part describes the current system. The
second part, “Where it started”, is the small first version that the tickets in
`change-specs/` built on. Where the two differ, the first part is right.

## Current system

- `Game.Api` (5101) is the browser's only backend. It serves the SPA, owns
  tables, rounds and bets in `App_Data/roulette.db`, settles every bet in a
  shared round against one stored draw, and persists payout orders in an outbox.
- `Leaderboard.Api` (5102) accepts one idempotent report per round and ranks
  aggregate scores by score descending, then name ascending. Each row has
  `playerId`, `playerName` and `score`; `playerId` is `null` for results reported
  without one. Its state is intentionally in memory.
- `Identity.Api` (5103) owns local accounts and bearer sessions. Human test
  accounts are `alice/password` and `bob/password`; cautious and bold NPC
  accounts use the password `password`. The page shows them by name: `cautious-1`
  to `cautious-3` are Clara, Carl and Cora, `bold-1` to `bold-3` are Bruno, Bella
  and Boris. The symbol 🐢 or 🔥 comes from the player ID, not from the name.
- `Wallet.Api` (5104) owns `App_Data/wallet.db`. It gives each account 100
  points, supports fixed 50-point top-ups, reserves a unique bet stake, and
  books idempotent ledger orders. Balance is the sum of ledger amounts.
- `Npc.Worker` has no port or database. It logs in and places cautious or bold
  bets exclusively through Game HTTP endpoints.

The lobby contains `classic` and `vip` tables. A spectator can see table state,
NPC bets, and results. An authenticated player can place even, odd, red, black,
or single-number bets with stakes from 1 to 10. The page offers stakes of 1, 2, 5 and
10 as piles of coins; several bets per round are allowed. Zero loses outside bets; a
number win has a 35-point score profit and a total wallet credit of 36 times
stake.

Game validates each bearer token over HTTP with Identity. Bet acceptance uses a
client request ID and a wallet reservation keyed by deterministic bet ID.
Settlement, score changes, and payout outbox rows commit together. Wallet
entries use stable IDs, so retries cannot duplicate a stake or payout.
Leaderboard scores are reported once per player per settled round as one
round-level batch.

The page is in English and German. A switch in the header changes the language, and
the browser remembers it. A question mark at each area shows a short help text next to it, on hover, focus or tap. In the demo, name and `Play` blink until the visitor plays, and a tooltip there says that a nickname is enough.

Authenticated history and receipt routes expose only the requesting player's
bets and ledger entries. Structured bet-decision events include request, round,
player, decision, and ledger references. `/api/monitoring/alerts` reports
synthetic repeated-request and repeated-rejection patterns.

## Browser demo

`Roulette.Web` runs the game in the visitor's browser tab, as static files and
without the services above. The page opens at Classic, where Clara, Carl,
Bruno and Bella bet in every round. Cora and Boris play at VIP. A computer player without enough points gets a 50-point top-up.

A visitor watches, or enters a name of 1 to 20 characters and plays with 100
points. There is no password. Until then the name field and `Play` softly get lighter and
darker. The browser remembers the name. `Change name` keeps
balance, bets, score and history. A reload starts a new game. Rules, stakes,
phases and top-ups are the same as in the current system. There are no receipts,
ledger or monitoring.

`Roulette` in the header and `Info` open a dialog with copyright, licence and links to
the repo, imprint, privacy policy and GitHub issues. `Recommend Roulette` copies a short text with the
address of the page, or opens the share menu on phones.

## Routes

- Game: auth proxy, `/api/me`, `/api/tables`, table state and bets, round close,
  `/api/history`, round receipts, wallet top-up, leaderboard proxy, monitoring,
  and `/health`.
- Identity: `/api/login`, `/api/logout`, session validation, and `/health`.
- Wallet: account ensure/balance/top-up, reservations, ledger entry/listing, and
  `/health`.
- Leaderboard: `POST /api/results`, `GET /api/leaderboard`, and `/health`.

## Run it

From the solution root, start the four APIs in separate terminals:

```text
dotnet run --project src/Leaderboard.Api --no-launch-profile -- --urls http://localhost:5102
dotnet run --project src/Identity.Api --no-launch-profile -- --urls http://localhost:5103
dotnet run --project src/Wallet.Api --no-launch-profile -- --urls http://localhost:5104
dotnet run --project src/Game.Api --no-launch-profile -- --urls http://localhost:5101
```

Optionally start one or more NPC instances:

```text
dotnet run --project src/Npc.Worker -- --Npc:GameUrl=http://localhost:5101 --Npc:Name=cautious --Npc:Count=2 --Npc:Strategy=cautious --Npc:Table=classic
dotnet run --project src/Npc.Worker -- --Npc:GameUrl=http://localhost:5101 --Npc:Name=bold --Npc:Count=2 --Npc:Strategy=bold --Npc:Table=vip
```

Open `http://localhost:5101`. Run verification with `dotnet test` and
`dotnet format --verify-no-changes`.

---

# Where it started

The specification of the first version, kept to show how the game grew.

## Goal

A small roulette game with play money. It starts with one playable flow. In a second step, it gets a separate leaderboard service. The service boundary must be visible in the code, in the tests and when debugging. To run it locally, the .NET SDK, a browser and two processes are enough.

## Game flow

1. In the browser, enter a player name, the bet “even” or “odd” and a stake from 1 to 10 virtual points.
2. The game service checks the input and draws a number from 0 to 36 on the server. Each round has exactly one bet. The 0 loses for both bet types. A win counts as `+stake`, a loss as `-stake`.
3. The game service stores the round in SQLite with ID, player name, bet, stake, drawn number and score change. The page shows the result.
4. The game service reports the finished round to the leaderboard service. The page shows the leaderboard with the sum of score changes per player name. For this local version, the trimmed player name is enough as an identifier.

## Projects

| Project | Responsibility |
| --- | --- |
| `src/Game.Api` | ASP.NET Core in C#. Serves a small page from `wwwroot`, settles rounds, stores them in SQLite and talks to the leaderboard over HTTP. |
| `src/Leaderboard.Api` | Separate ASP.NET Core API. Receives round results and calculates the leaderboard in memory. |
| `tests/Roulette.Tests` | Tests the game rules and the data exchange over the HTTP interface. |

All projects are in one .NET solution in one repository (a monorepo). `Game.Api` and `Leaderboard.Api` each run as their own process on their own port. They do not reference each other as projects and do not share a database. The browser page calls only `Game.Api`. This service forwards leaderboard requests. Later services can also be started on their own.

## Ports

| Service | Port | From |
| --- | --- | --- |
| Workbench (separate repository) | 5100 | start |
| `Game.Api` | 5101 | base version |
| `Leaderboard.Api` | 5102 | base version |
| `Identity.Api` | 5103 | CS-11 |
| `Wallet.Api` | 5104 | CS-14 |

`Npc.Worker` (CS-10) needs no port. It only calls `Game.Api` over HTTP.

## Database

The SQLite file is `src/Game.Api/App_Data/roulette.db`. The game service creates the folder, the file and the table at first start. The path is relative to the project folder. The database file stays local, and Git ignores it.

## HTTP interfaces

| Service | Route | Behavior |
| --- | --- | --- |
| Game | `POST /api/rounds` | Accepts `playerName`, `bet` (`even` or `odd`) and `stake`. Returns the round ID, winning number, score change and the status of the leaderboard report. Invalid input returns HTTP 400. |
| Game | `GET /api/leaderboard` | Returns the leaderboard from the leaderboard service. If that service is not reachable, the game service returns HTTP 503 and the page shows a notice. |
| Leaderboard | `POST /api/results` | Accepts `roundId`, `playerName` and `scoreDelta`. The same round counts only once per run of the leaderboard service. |
| Leaderboard | `GET /api/leaderboard` | Returns player name and score, sorted by score, highest first. Equal scores are sorted by name. |
| Every API | `GET /health` | Returns HTTP 200 as soon as the service accepts requests (`MapHealthChecks`). The workbench uses this endpoint to show service status. This also applies to the later services `Identity.Api` and `Wallet.Api`. |

The game service stores the round **before** it reports to the leaderboard. If the leaderboard is not reachable or does not answer in time, the page still shows the game result. It also shows that the leaderboard was not updated. The base version tries delivery once. After a restart, the leaderboard starts empty. The rounds stay in SQLite.

## Run locally

Run these commands in the solution root. They are the same in the macOS Terminal and in Windows PowerShell. A `global.json` in the root sets the .NET SDK: .NET 10 LTS with `rollForward` set to `latestFeature`. `dotnet --version` shows which SDK the folder uses.

Restore and test once:

```text
dotnet --version
dotnet restore
dotnet test
```

Terminal 1, leaderboard service:

```text
dotnet run --project src/Leaderboard.Api --no-launch-profile -- --urls http://localhost:5102
```

Terminal 2, game service:

```text
dotnet run --project src/Game.Api --no-launch-profile -- --urls http://localhost:5101
```

In the local configuration of `Game.Api`, `Leaderboard:BaseUrl` is `http://localhost:5102`. Open `http://localhost:5101` in the browser, play a round and check the result in the leaderboard. Stop each service with `Ctrl+C`.

## Build steps and acceptance

1. **Build the game core.** Build `Game.Api` with a browser form and one round that can be settled. Test the payout rules with fixed winning numbers.
2. **Add SQLite.** Store rounds locally. Restart the game service and check that an earlier result is still in the database.
3. **Move the leaderboard out.** Start the second process, play a round and check that the points appear in the browser. Report the same round ID twice to the leaderboard and check that it counts once.
4. **Check service failure.** Stop the leaderboard service, play another round and check the notice on the page. The result must be stored in SQLite and still be shown.

These four steps complete the base version. Start the services directly with `dotnet run`.

## Change specs

The `CS` specs build on the base version. Each spec builds only on specs with a lower number. Local .NET processes and SQLite stay enough for all of them.
