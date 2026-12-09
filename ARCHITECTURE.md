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
| `Roulette.Tests` | none | Rule and service-boundary tests |

`Game.Api` has no project reference to another API. The APIs do not share a
database. Tests may reference API assemblies to host them in process.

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
