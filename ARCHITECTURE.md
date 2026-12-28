# Architecture · Roulette

The solution is a local multi-process .NET 10 system. The browser has one backend
origin; every cross-service boundary is HTTP.

## Processes

| Project | Port | Data ownership |
| --- | ---: | --- |
| `Game.Api` | 5101 | Tables, rounds, bets, settlement outbox, decision events |
| `Leaderboard.Api` | 5102 | Idempotent round reports and in-memory scores |
| `Identity.Api` | 5103 | Test accounts and expiring bearer sessions |
| `Wallet.Api` | 5104 | Accounts, reservations, balances and immutable ledger |
| `Npc.Worker` | none | Stateless HTTP client that places deterministic NPC moves |
| `Roulette.Rules` | none | Class library: payout rules and the bets of the computer players |
| `Roulette.Demo` | none | Class library: the whole game in memory, for the browser demo |
| `Roulette.Web` | none | Static page that runs `Roulette.Demo` as WebAssembly |
| `Roulette.Tests` | none | Rule, demo and service-boundary tests |

`Game.Api` has no project reference to another API. The APIs do not share a
database. `Game.Api`, `Npc.Worker` and `Roulette.Demo` reference `Roulette.Rules`,
which has no state and no dependencies. Tests may reference API assemblies to host them in process.

## Calls and trust

```text
Browser ───────────────► Game.Api
Npc.Worker ────────────► Game.Api
                          ├── validates bearer tokens ─► Identity.Api
                          ├── reserves/books money ───► Wallet.Api
                          └── reports round totals ───► Leaderboard.Api
```

The browser never calls the other APIs. A player ID comes only from a session
validated by `Identity.Api`; display names in requests are not trusted.

## Inside Game.Api

`Game.Api` runs two background services in the same process. They have no port
and are not separate entries in the process table.

- `CroupierService` ticks every 200 ms and advances each table on its own clock:
  `place-bets`, `last-bets`, `rien-ne-va-plus`, `spinning`, `result`, then
  `settled` and a new `place-bets` round. The winning number is drawn when the
  round enters `spinning` and is stored once. Phase lengths come from
  `Croupier:*`. A table’s first round is offset by
  `index * Croupier:TableStartDelaySeconds` (Classic is 0, VIP is 1).
- `SettlementOutboxWorker` retries wallet bookings and leaderboard reports for
  rounds that are in `result` or `settled`.

## Page texts

`Game.Api/wwwroot/texts.js` holds all texts of the page in English and German,
for both versions. HTML elements name a key in `data-text`, and scripts call
`t(key, values)`. A switch in the header changes the language without a reload.
The choice is kept in `localStorage`; without one, the browser language decides.

Errors that a player can cause have a fixed `code` next to the English `error`:
`invalid-bet`, `insufficient-balance`, `round-closed`, `table-missing`, and in the
demo `invalid-name` and `name-needed`. The page shows its own text for a known
code and `error` otherwise.

## Browser demo

`Roulette.Web` is a second way to run the game, without any of the processes
above. It is published as static files.

```text
app.js ─► demo.js ─► DemoHost.Send (WebAssembly) ─► DemoApi ─► DemoGame
```

- `DemoGame` holds tables, bets, balances, scores and computer players for one
  visitor. Every request first brings the tables up to the current time. There is
  no background timer. Rounds missed in a hidden tab are not replayed.
- `DemoApi` answers the `Game.Api` routes that the page uses, with the same JSON
  shapes. When such a route changes, change both.
- `app.js`, `texts.js`, `styles.css` and `icon.svg` have one source in `Game.Api/wwwroot`. The build of
  `Roulette.Web` includes them. `demo.js` sets `window.rouletteDemo`, and `app.js`
  then sends its requests there instead of to a server.
- The player ID is fixed and the name is only a label. The name is kept in
  `localStorage`. Everything else is gone after a reload.
- `about.js` belongs only to the demo and does not need the game. The privacy policy it links to is
  `rphki.com/<language>/privacy-roulette.html`. Change it when the page stores or sends something new.
- Phase lengths repeat the values from `Game.Api/appsettings.json`.

## Persistence and consistency

- `Game.Api/App_Data/roulette.db` stores independent tables, one open round per
  table, accepted bets, one stored draw, settlement results, wallet outbox
  orders, and structured bet decisions.
- `Wallet.Api/App_Data/wallet.db` stores accounts, a unique reservation per bet,
  and idempotent ledger entries. Balance is always the sum of ledger amounts.
- Leaderboard and identity sessions are intentionally in memory.
- Bet request identity is `(playerId, clientRequestId)`. Wallet reservation
  identity is `betId`. Payout identity is `payout:{betId}`.
- Closing a round updates its draw, all bet results, and payout outbox rows in
  one Game SQLite transaction. Repeating close for that round returns the same
  stored result.
- Outbox delivery may be retried. Wallet entry IDs and leaderboard round IDs
  make retries safe.

## Configuration

`Game.Api` uses `Leaderboard:BaseUrl`, `Identity:BaseUrl`,
`Wallet:BaseUrl`, optional `Game:DatabasePath`, and `Croupier:PlaceBetsSeconds`,
`Croupier:LastBetsSeconds`, `Croupier:RienNeVaPlusSeconds`,
`Croupier:SpinningSeconds`, `Croupier:ResultSeconds`, and
`Croupier:TableStartDelaySeconds`. Wallet supports optional
`Wallet:DatabasePath`. The worker uses `Npc:GameUrl`, `Npc:Name`, `Npc:Count`,
`Npc:Strategy`, and `Npc:Table`.
