# Taskix

Task board and shared memory for LLM agents. Taskix tracks its own work on the board with key `TSK`: call `brief` with this repository's folder at the start of a session.

## Layout

- `src/Taskix.Core`: SQLite schema and migrations (`Database`), every write (`TaskixService.cs`), every read (`TaskixService.Queries.cs`).
- `src/Taskix.Mcp`: the `taskix` executable. `taskix mcp` serves the tools over stdio; the agent-facing instructions are in `Instructions.cs`.
- `tests/Taskix.Tests`: service tests against a temp database, plus a real stdio session against the built `taskix.exe`.

## Invariants

- Every write goes through `TaskixService.Write` and logs its `activity` rows in the same transaction. Never write to the database any other way: the activity log is both the history and the change feed.
- Data lives in `%USERPROFILE%\.taskix\taskix.db`, or under `TASKIX_HOME` when it is set. Never under AppData.

## Build and test

```
dotnet build Taskix.slnx
dotnet test --solution Taskix.slnx --no-build
```

Tests use Microsoft.Testing.Platform (opted in through `global.json`). Every test creates its own database under `%TEMP%\taskix-tests` and launches the server with `TASKIX_HOME` set there, so test runs never touch the real board.

## Installing

`scripts/install.ps1` publishes to `%USERPROFILE%\.taskix\bin`. Claude Code runs that copy as the user-scope MCP server `taskix` (registered in `~/.claude.json`). Publishing fails while a running session holds `taskix.exe`.
