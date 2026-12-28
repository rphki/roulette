# Agent instructions · Roulette

Read `SPEC.md` for behavior and acceptance. Read `ARCHITECTURE.md` before changing service boundaries, ports, data storage, or in-process services such as the croupier and the settlement outbox. When a change moves one of those, update `ARCHITECTURE.md` in the same change.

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
ci/check.sh fast
```

`ci/check.sh` holds the checks for every change: build, test, Semgrep and a Claude review. `ci/check.sh fast` runs build and test. Run it before you finish. The Git pre-commit hook and the Claude Stop hook run it too.

`ci/mr.sh` runs a merge request from the terminal: `implement`, `diff`, `approve` and `reject`. The Workbench does not call it. The Workbench runs merge requests with its own code and uses only `ci/check.sh` from this repo.

Run one test filter when that is enough:

```text
dotnet test --filter FullyQualifiedName~NameOfTest
```

Start services from the solution root:

```text
dotnet run --project src/Leaderboard.Api --no-launch-profile -- --urls http://localhost:5102
dotnet run --project src/Game.Api --no-launch-profile -- --urls http://localhost:5101
```

## Change specs

- New Roulette tickets are `change-specs/CS-<nn>.md` in this repo.
- Do not put `CS-*` tickets in the Workbench repo. Its `change-specs/` folder is for `WB-*` and `FIX-*` only.
- `change-specs/status.json` records acceptance and completion. The key is the ticket id, for example `CS-28`. `approved: true` means the spec was accepted. `done: true` means the work is finished. A missing key means the ticket is still open.
- Do not delete a finished spec. Do not mark a ticket done before its change is committed.
- When you finish a ticket by hand, set both `approved` and `done` to true for that id and include `change-specs/status.json` in the same commit. The Workbench hides done tickets. Leaving the entry out keeps a finished ticket on the open list.

## Boundaries

- `Game.Api` and `Leaderboard.Api` do not reference each other as projects.
- They do not share a database. The leaderboard stays in memory.
- The browser calls only `Game.Api`. That service forwards leaderboard requests.
- Use the ports in `ARCHITECTURE.md`.
- `Roulette.Rules` has no state and no dependencies. `Roulette.Demo` references only `Roulette.Rules`.
- Texts for players go into `Game.Api/wwwroot/texts.js`, in English and German. Do not write them into HTML or other scripts.
- `Roulette.Web` has no copy of `app.js`, `texts.js`, `styles.css` or `icon.svg`. It includes them from `Game.Api/wwwroot`. A change there must work in both versions.
- Test payout rules with a fixed winning number, not with live randomness.
- Do not commit files under `src/Game.Api/App_Data/`.

## After a change

```text
dotnet test
dotnet format --verify-no-changes
```
