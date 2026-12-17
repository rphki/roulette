# FIX-02 · SQLite runs without a system library

## Bug report

On Windows, `Game.Api` and `Wallet.Api` stop at startup. The tests that open a database fail the same way. The error says that the native library `sqlite3` cannot be loaded. On macOS and most Linux systems the error does not appear, because the system ships `libsqlite3`.

## Findings

- `Game.Api.csproj` and `Wallet.Api.csproj` reference `Microsoft.Data.Sqlite.Core` and `SQLitePCLRaw.provider.sqlite3`.
- `provider.sqlite3` brings no native SQLite. It loads the `sqlite3` library of the operating system. Windows has no `sqlite3.dll` in its search path.
- `GameStore.Initialize` and `Wallet.Api/Program.cs` select this provider with `SQLitePCL.raw.SetProvider(new SQLitePCL.SQLite3Provider_sqlite3())`.
- `README.md` and `AGENTS.md` do not mention that a system SQLite is required.

## Change

1. Replace `Microsoft.Data.Sqlite.Core` and `SQLitePCLRaw.provider.sqlite3` with `Microsoft.Data.Sqlite` in both projects. This package brings the native SQLite for Windows, macOS and Linux with it.
2. Remove both `SQLitePCL.raw.SetProvider(...)` calls. The package initializes its own provider.
3. Keep database paths, schema and behavior unchanged.

## Acceptance

- No project references `SQLitePCLRaw.provider.sqlite3`, and no code calls `SetProvider`.
- On a Windows machine without any installed SQLite, Leaderboard, Identity, Wallet and Game start. A round can be played and closed.
- Existing `App_Data/*.db` files open unchanged.
- `ci/check.sh fast` passes on macOS and Windows.
