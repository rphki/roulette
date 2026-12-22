# Roulette

A roulette game with play money, built as a set of small .NET 10 services. It is a practice project for C# and for working with [Claude Code](https://code.claude.com/docs) in a controlled way: every change starts as a written spec, runs through automatic checks, and is merged by a person.

The companion repo [roulette-workbench](https://github.com/rphki/roulette-workbench) is a local web app that drives this process and starts the services.

## What it shows

- **Services with clear boundaries.** Game, identity, wallet and leaderboard are separate ASP.NET Core processes. They talk only over HTTP and share no database.
- **Money handled carefully.** The wallet keeps an immutable ledger. A repeated request never books twice. An outbox retries payouts until they arrive.
- **Specs before code.** Each ticket in [`change-specs/`](change-specs/) names the change and how to accept it.
- **AI with guardrails.** Claude Code implements a spec on its own branch. Build, tests, Semgrep and a read-only Claude review check the result.
- **Security findings as tickets.** A ZAP scan led to `FIX-03`, `FIX-04` and `FIX-05`: three missing security headers, each fixed with a regression test.

```text
Browser ───────► Game.Api     ├─► Identity.Api      test accounts, sessions
NPC bots ──────► (page, API)  ├─► Wallet.Api        balances, ledger
                              └─► Leaderboard.Api   scores
```

More detail: [`ARCHITECTURE.md`](ARCHITECTURE.md) for the structure, [`SPEC.md`](SPEC.md) for the behavior, [`AGENTS.md`](AGENTS.md) for the rules that coding agents follow.

## How a change gets in

1. Write a spec in `change-specs/`. A person approves it.
2. Claude Code implements it on a branch `mr/<id>` in its own Git worktree.
3. `ci/check.sh` runs build, tests, Semgrep and a Claude review.
4. A person reads the diff and approves or rejects it. Nothing merges on its own.

The Workbench runs these steps from the browser. `ci/mr.sh` does the same with fewer steps from the terminal.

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

Start the four services, each in its own terminal, or use “Start all” in the Workbench:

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

## License

[MIT](LICENSE)
