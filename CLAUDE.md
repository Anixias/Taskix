# Taskix

Task board and shared memory for LLM agents. Taskix tracks its own work on the board with key `TSK`: call `brief` with this repository's folder at the start of a session.

## Layout

- `src/Taskix.Core`: SQLite schema and migrations (`Database`), every write (`TaskixService.cs`), every read (`TaskixService.Queries.cs`).
- `src/Taskix.Mcp`: the `taskix` executable. `taskix mcp` serves the tools over stdio; the agent-facing instructions are in `Instructions.cs`.
- `src/Taskix.App`: the Avalonia 12 desktop app (`Taskix.exe`). Window chrome, palette and acrylic come from the user's Effigia project (`Views/WindowAppearance.cs`, `App.axaml`). Icons are Octicons in `Controls/Octicon.cs`: add a glyph by copying its 16px path from `@primer/octicons` `build/data.json`.
- `tests/Taskix.Tests`: service tests against a temp database, a real stdio session against the built `taskix.exe`, and headless UI tests of the app (`AppTests.cs`).

## Invariants

- Every write goes through `TaskixService.Write` and logs its `activity` rows in the same transaction. Never write to the database any other way: the activity log is both the history and the change feed.
- Data lives in `%USERPROFILE%\.taskix\taskix.db`, or under `TASKIX_HOME` when it is set. Never under AppData. The app's window placement and selected project go in `app.json` in the same folder, written only by the real app on close.
- The app changes what it shows only from the activity log: a write from the UI goes through `MainViewModel.Write`, which then polls the log like it does for agents' writes. The user's actor name is `user`.

## Build and test

```
dotnet build Taskix.slnx
dotnet test --solution Taskix.slnx --no-build
```

Tests use Microsoft.Testing.Platform (opted in through `global.json`). Every test creates its own database under `%TEMP%\taskix-tests` and launches the server with `TASKIX_HOME` set there, so test runs never touch the real board.

To see the app, capture screenshots of a snapshot copy of the real board in light and dark (PNGs in `%TEMP%\taskix-captures`):

```
$env:TASKIX_CAPTURE = '1'; tests/Taskix.Tests/bin/Debug/net11.0/Taskix.Tests.exe -method Taskix.Tests.AppTests.CaptureTheRealBoard
```

To run the real app on something other than the real board, set `TASKIX_HOME` to a folder holding a copy of `taskix.db` before starting `src/Taskix.App/bin/Debug/net11.0/Taskix.exe`.

## Installing

`scripts/install.ps1` publishes to `%USERPROFILE%\.taskix\bin`. Claude Code runs that copy as the user-scope MCP server `taskix` (registered in `~/.claude.json`). Publishing fails while a running session holds `taskix.exe`.
