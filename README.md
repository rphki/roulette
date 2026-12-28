# Roulette

**A playground for learning C# and .NET with a small microservices app. Part 1 of 2.**

Tutorials often stop at a single project. Real systems have several services that call each other, fail one at a time and must still get the numbers right. This repo is a sample app in between: small enough to read in an afternoon, complex enough to have real problems. You can run it, read it, break it and change it.

The app is a roulette game with play money. You log in, place bets at a shared table and see the wheel, your balance and a leaderboard. Computer players can join.

**[Watch or play the demo in your browser](https://roulette.rphki.com/)**, without installing anything. The demo shows the game, not the microservices: the same rules run as WebAssembly in one browser tab.

[![The game in the browser demo: lobby and leaderboard on the left, wheel and betting table in the middle, bets and results on the right](docs/game.png)](https://roulette.rphki.com/)

It is one half of a pair:

| Repo | What it is | What you can explore |
| --- | --- | --- |
| **roulette** (this repo) | the sample app | how a C# app with a backend and microservices is built |
| [roulette-workbench](https://github.com/rphki/roulette-workbench) | a local web app that runs the game and changes it | operating services, and agentic CI/CD with Claude Code |

This repo works on its own. The Workbench is the next step, when you want to run the services with one click or let Claude Code change the game.

## How it is built

```mermaid
flowchart LR
    browser[Browser] --> game
    npc[Npc.Worker<br/>computer players] --> game
    game[Game.Api<br/>page, tables, bets, rounds] -->|who is this?| identity[Identity.Api<br/>accounts, sessions]
    game -->|reserve and book money| wallet[Wallet.Api<br/>balances, ledger]
    game -->|report results| leaderboard[Leaderboard.Api<br/>scores]
```

Each box except the browser is its own process. The services talk only over HTTP and share no database.

## What you can learn here

| Question | Where to look |
| --- | --- |
| How do services call each other over HTTP, and what happens on an error? | [`ServiceClients.cs`](src/Game.Api/ServiceClients.cs) |
| How does a service run work in the background, on a clock? | [`CroupierService.cs`](src/Game.Api/CroupierService.cs) moves each table from phase to phase |
| How do we make sure money is never booked twice? | [`Wallet.Api/Program.cs`](src/Wallet.Api/Program.cs): a ledger where every entry has a fixed ID |
| What if another service is down when a round ends? | [`SettlementOutboxWorker.cs`](src/Game.Api/SettlementOutboxWorker.cs): an outbox tries again until it works |
| How does a login work across services? | [`Identity.Api/Program.cs`](src/Identity.Api/Program.cs) issues a token, `Game.Api` asks whether it is valid |
| Where do business rules live, and how do we test them? | [`BettingRules.cs`](src/Roulette.Rules/BettingRules.cs) and its [tests](tests/Roulette.Tests/UnitTest1.cs) |
| How do we test a whole service without starting it by hand? | [`ServiceIntegrationTests.cs`](tests/Roulette.Tests/ServiceIntegrationTests.cs) |
| How do we write logs that a program can search? | [`GameLog.cs`](src/Game.Api/GameLog.cs) |

[`ARCHITECTURE.md`](ARCHITECTURE.md) explains the structure in more detail.

## Run it

You need Git and the .NET 10 SDK. SQLite comes with the NuGet packages.

**.NET 10, not 11.** `global.json` accepts any 10.0 SDK. A newer major version such as .NET 11 does not work, but it can be installed next to .NET 10.

- **Any system:** the installer from [dotnet.microsoft.com](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)
- **Windows:** `winget install Microsoft.DotNet.SDK.10`
- **macOS with Homebrew:** `brew install dotnet@10`. Plain `brew install dotnet` installs .NET 11. Homebrew does not put `dotnet@10` on the `PATH`, so add this line to `~/.zshrc`:

  ```text
  export PATH="$(brew --prefix dotnet@10)/bin:$PATH"
  ```

Check it in this folder: `dotnet --version` must print a 10.0 version.

Start the four services with `./start.sh` and stop them with `Ctrl+C`. On Windows, run it in Git Bash. You can also use “Start all” in the Workbench, or start each service in its own terminal:

```text
dotnet run --project src/Leaderboard.Api --no-launch-profile -- --urls http://localhost:5102
dotnet run --project src/Identity.Api --no-launch-profile -- --urls http://localhost:5103
dotnet run --project src/Wallet.Api --no-launch-profile -- --urls http://localhost:5104
dotnet run --project src/Game.Api --no-launch-profile -- --urls http://localhost:5101
```

Open `http://localhost:5101` and log in with `alice` / `password` or `bob` / `password`. These are local test accounts. The app is made for `localhost`, not for the internet.

To add computer players:

```text
dotnet run --project src/Npc.Worker -- --Npc:GameUrl=http://localhost:5101 --Npc:Name=cautious --Npc:Count=2 --Npc:Strategy=cautious --Npc:Table=classic
```

Stop each process with `Ctrl+C`.

## The browser demo

The [demo](https://roulette.rphki.com/) needs no server. Every visitor has their own table with computer players, enters a name instead of a login, and starts again after a reload. [`src/Roulette.Demo`](src/Roulette.Demo) holds the game in memory, [`src/Roulette.Web`](src/Roulette.Web) brings it to the browser.

Build it with the .NET 10 SDK:

```text
dotnet publish src/Roulette.Web -c Release -o publish
```

Upload the content of `publish/wwwroot` to any web space. It works in a subfolder too. To look at it locally, serve that folder with any static file server. Opening `index.html` as a file does not work.

On GitHub, the `pages` workflow deploys the demo to GitHub Pages. It starts only on demand:

```text
gh workflow run pages.yml
```

In a fork, first choose “GitHub Actions” as the source under Settings → Pages.

## Things to try

- **Follow one bet.** Start in `app.js`, go through `Game.Api` to the wallet and find the booking in the ledger. Which services does it touch?
- **Stop a service.** Stop `Leaderboard.Api` and play on. Then try the same with `Wallet.Api`. Why does the game react differently?
- **Break a rule.** Change the payout for a single number in `BettingRules.cs` and run `dotnet test`. Which tests notice?
- **Add a bet.** Dozens (1 to 12, 13 to 24, 25 to 36) pay 2 to 1. Which files have to change?
- **Add a computer player.** `Npc.Worker` knows a cautious and a bold strategy. Write a third one.

You can do all of this by hand, or give the task to Claude Code and check its work.

## Working with Claude Code

The repo is prepared for coding agents. The files show one way to do that:

- [`AGENTS.md`](AGENTS.md) holds the commands and rules for agents. `CLAUDE.md` imports it.
- [`SPEC.md`](SPEC.md) describes what the game does.
- [`change-specs/`](change-specs/) holds one ticket per change. They show how the game grew step by step: `CS` tickets are features, `FIX` tickets are fixes, for example for findings of a security scan.
- [`ci/check.sh`](ci/check.sh) runs all checks. One of them is a headless Claude review, in [`ci/review.sh`](ci/review.sh).
- [`ci/mr.sh`](ci/mr.sh) lets Claude implement a ticket on its own branch, from the terminal.

The [Workbench](https://github.com/rphki/roulette-workbench) puts these pieces together: tickets, Claude Code, checks, security scans and a person who decides on the merge.

## Checks

```text
ci/check.sh fast     build and tests
ci/check.sh          also Semgrep and the Claude review
```

The full run needs `semgrep`, `jq` and Claude Code. On Windows, run the scripts in Git Bash. To run the fast checks before every commit, turn on the hook once per clone:

```text
git config core.hooksPath .githooks
```

On GitHub, the `checks` workflow runs build, tests and formatting on Linux and Windows. It starts on demand or when a release is published, never on a push:

```text
gh workflow run checks.yml
```

## Use it as your own

This is a playground I prepared for you to take and use. Clone or fork it and change whatever you like in your own copy. I do not take code contributions here. If you find a bug, you are welcome to open an issue.

## Author

Raphael Kirchner · [rphki.com](https://rphki.com)

## License

[MIT](LICENSE). The icon and the photo of Raphael Kirchner are excluded: all rights reserved.
