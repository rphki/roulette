# Architecture · Roulette base

One .NET solution in this repository. Routes, contracts and acceptance are in `SPEC.md`.

## Projects

| Project | Role |
| --- | --- |
| `src/Game.Api` | ASP.NET Core. Serves `wwwroot`, settles rounds, stores them in SQLite, calls the leaderboard over HTTP. |
| `src/Leaderboard.Api` | Separate ASP.NET Core process. Receives round results and builds the leaderboard in memory. |
| `tests/Roulette.Tests` | Game rules and HTTP exchange. |

`Game.Api` and `Leaderboard.Api` do not reference each other as projects. They do not share a database. Each process has its own port. Later services stay separately startable.

## Ports

| Service | Port |
| --- | --- |
| `Game.Api` | 5101 |
| `Leaderboard.Api` | 5102 |

`Leaderboard:BaseUrl` in `Game.Api` is `http://localhost:5102`.

## Data

- SQLite file: `src/Game.Api/App_Data/roulette.db`
- The game service creates the folder, file and table at first start.
- Path is relative to the project folder.
- Leaderboard state is in memory and empty after a restart.
- Rounds stay in SQLite after a restart.

## Call path

Browser → `Game.Api` → `Leaderboard.Api` over HTTP. The browser never calls the leaderboard directly.
