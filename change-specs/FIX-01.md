# FIX-01 · Login appears dead and Close and draw returns 500

## Bug report

After starting Roulette, the UI looked mostly fine (lobby tables visible), but gameplay failed:

1. **Login.** Clicking “Log in” did nothing visible. No success state, no error in the login section.
2. **Close and draw.** After Watch / join on a lobby table, “Close and draw” showed `500 Internal Server Error` under that button.

## Findings

### Login

- `Game.Api` proxies login to `Identity.Api` (`:5103`) and `/api/me` needs `Wallet.Api` (`:5104`). With only Game (+ Leaderboard) running, login fails.
- Login and session errors were written to `#notice`, which lives **inside** the hidden `#table-view`. Failures were invisible on the login screen.
- When `/api/me` failed after a successful token (e.g. Wallet down), `refreshMe` cleared the token with an empty `catch` and left the user as spectator with no message.
- `roulette/README.md` still documented only Leaderboard + Game, which pushed a broken local start.

### Close and draw

- `POST /api/tables/{id}/close` settles the round, then builds leaderboard payload via SQL `SUM(ScoreDelta)`.
- `Microsoft.Data.Sqlite` often returns aggregate integers as **Int64**. Calling `SqliteDataReader.GetInt32` on that value throws `InvalidCastException`, which the close endpoint did not catch → HTTP 500.
- The same pattern exists for other aggregate reads (`COUNT(*)`, alert counts). It can surface as soon as a round has bets (including NPC bets).

## Change

1. Keep a always-visible status area for login and global errors; keep table notices in the table view.
2. On login / `/api/me` failure, show a clear message (including when Identity or Wallet is unreachable). Do not silently drop the session without explaining why.
3. Read SQLite integer columns and aggregates through a helper that accepts Int32/Int64 (and nulls where expected).
4. Update `README.md` so local run starts Leaderboard, Identity, Wallet, and Game.

## Acceptance

- With all four APIs up, `alice` / `password` logs in and shows name + balance in the header.
- If Identity or Wallet is down, the login section shows an error instead of doing nothing.
- Watch / join → Close and draw on a table with zero or more bets returns success (not 500); last result updates.
- `dotnet test` and `dotnet format --verify-no-changes` pass.
