# Taskix

Task board and shared memory for LLM agents. Taskix tracks its own work on the board with key `TSK`: call `brief` with this repository's folder at the start of a session.

## Layout

- `src/Taskix.Core`: SQLite schema and migrations (`Database`), every write (`TaskixService.cs`), every read (`TaskixService.Queries.cs`).
- `src/Taskix.Mcp`: the `taskix` executable. `taskix mcp` serves the tools over stdio; `taskix serve [--port 7311]` serves the same tools over Streamable HTTP at `http://127.0.0.1:<port>/mcp`, loopback only, rejecting requests whose `Host` or `Origin` is not loopback. HTTP agents name themselves with `?agent=<name>` on that URL (that name becomes the actor; without it the actor is `<client>#http`); stdio agents get a random per-process tag. The agent-facing instructions are in `Instructions.cs`.
- `src/Taskix.App`: the Avalonia 12 desktop app (`Taskix.exe`). Window chrome, palette and acrylic come from the user's Effigia project (`Views/WindowAppearance.cs`, `App.axaml`). Icons are Octicons in `Controls/Octicon.cs`: add a glyph by copying its 16px path from `@primer/octicons` `build/data.json`.
- `src/Taskix.Launcher`: the installed `taskix.exe` that runs the newest installed version, and the installer that activates builds (see Installing).
- `tests/Taskix.Tests`: service tests against a temp database, a real stdio session against the built `taskix.exe`, and headless UI tests of the app (`AppTests.cs`).

## Invariants

- Every write goes through `TaskixService.Write` and logs its `activity` rows in the same transaction. Never write to the database any other way: the activity log is both the history and the change feed.
- Data lives in `%USERPROFILE%\.taskix\taskix.db`, or under `TASKIX_HOME` when it is set. Never under AppData. The app's window placement and selected project go in `app.json` in the same folder, written only by the real app on close.
- Older builds keep running against the same board (sessions started before an install keep their version), so schema migrations in `Database` must be additive (new columns with defaults, rebuilt indexes), and existing enum values (`Status`, `EntryKind`, `ActivityKind`, ...) must never gain members: an older build reading an unknown value fails.
- Review flow: a task's Design (what should be built, written before building) and Summary (what was done) are fields of the task. Agents finish with `submit_for_review`, which sets the summary, moves the task to review and releases the claim (entering review, done or dropped always releases it). The user approves (done) or sends back (`TaskixService.SendBack`: comment and ready in one write) from the app's Review tab. `brief` lists sent-back tasks first, with the comment written in the same write (`TaskixService.Returned`), and agents are told to handle them before other work.
- Each task keeps a `session` link to the session that owns it (separate from the claim, so it survives review). Agents pass it on `claim_task` and `submit_for_review`; in the Claude app it is the `link` from `get_session` with "self", and the app's Open session buttons open it. Claude Code gives MCP servers no session id, so it can't be captured automatically.
- A project's key can change (`UpdateProject(key:)`): task refs follow the new key, and every former key stays in `project_aliases`, so refs written with an old key (in entries, summaries, history, agents' memory) still resolve. A key held by a project or as an alias can't be taken by another project. The app tracks projects by id, not key.
- Regions are named lanes inside a project (`TaskixService.Regions.cs`); a task is in at most one region (`tasks.region_id`, null for unassigned). Region changes are logged as `ProjectChanged` with fields `region`, `region description` and `region order`, and a task's move as `TaskChanged` field `region`, so no enum gains a member. Deleting a region unassigns its tasks, one logged change each. The board shows one lane per region (plus Unassigned when it has tasks, or when there are no regions).
- Board columns (`Controls/ColumnsPanel`) have bounded widths: 220 to 340 px with cards, 140 px when empty in every lane, 56 px when collapsed (one width per status, so lanes line up with the one pinned header row); extra width stays empty and a narrow window scrolls. Columns and regions collapse only when the user collapses them, and the app remembers that in `app.json`.
- A board cell shows 5 cards on a board with regions and 20 without, then an "N more" button (`BoardViewModel.CellLimit`). The selected card and the card the user last moved are always shown, and filtering shows every match.
- Wheel scrolling goes through `Controls/SmoothScrollPresenter` in every scroll area. `Controls/ScrollViewer.axaml` is Avalonia's Fluent `ScrollViewer` theme (12.2.2) with only the presenter replaced: compare it with the new version when upgrading Avalonia.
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

The user cannot run `.ps1` scripts: anything they run must be `.bat` or `.cmd`, with no PowerShell or VBScript inside.

Installs are versioned (`src/Taskix.Launcher`):

- The installer never sets a hotkey on the Start menu shortcut (the user doesn't want one by default); reinstalls keep a hotkey the user sets in the shortcut's properties. The app runs one window per board (`SingleInstance`, keyed on the board's path): launching it again brings the open window forward instead.
- `%USERPROFILE%\.taskix\taskix.exe` is the launcher, the one fixed entry point. With no arguments it starts the newest version's app; with `mcp` or `serve` it runs the newest version's server and relays its stdio. The Start menu shortcut and Claude Code's `taskix` MCP registration (`~/.claude.json`) point at it.
- Taskbar pins go through the launcher: the app identity `Taskix.Desktop` (`src/Shared/AppIdentity.cs`, compiled into the app, the launcher and the tests) is set on the Start menu shortcut, on the app process, and on the window together with a relaunch command naming the launcher, which passes its own path to the app in `TASKIX_LAUNCHER`. Without that variable (a dev run) the app sets no identity.
- `versions\<yyyyMMdd-HHmmss>\app` and `\server` hold complete builds. Running sessions keep the version they started on; anything started later gets the newest.
- `scripts/install.cmd` publishes the app, the server and the single-file launcher into `staging\`, then runs the staged launcher with `--install`, which moves the build into `versions\` in one rename, replaces `taskix.exe` only if it changed (renaming an in-use copy aside), deletes old versions and the pre-versioning `bin` and `app` folders once nothing runs from them (Windows refuses to move a folder that is in use, which is the test), and points the shortcut at the launcher. It writes `install.log`, which the script prints on failure.

The user runs the installer themselves: a session's writes to the Start menu (under AppData) never reach the user's real one. To check an install from a session, set `TASKIX_INSTALL` and `TASKIX_SHORTCUTS` to temp folders and `TASKIX_HOME` to a temp board before running it.
