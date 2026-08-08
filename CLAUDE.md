# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## What this is

A SimHub plugin (C# / .NET Framework 4.8 / WPF) that posts preset messages to Discord or a custom
webhook — on a bound wheel button, and automatically from telemetry (flag raised, pit lane
entry/exit, personal best lap).

`docs/architecture.md` is the detailed companion to this file. **Read it before changing the trigger
logic or anything touching threads.**

## Commands

**Build the plugin** — needs `SIMHUB_INSTALL_PATH` set (with trailing backslash). Use full-framework
MSBuild; `dotnet build` cannot build `RaceNotifier.csproj` (legacy WPF project needing
`PresentationBuildTasks`).

```powershell
& "C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe" `
  RaceNotifier.sln -restore -p:Configuration=Release
```

Use `-t:Rebuild` after editing `.cs` files. Incremental builds on this machine have been observed
skipping recompilation when the output DLL carries a future-dated mtime; verify the DLL's
`LastWriteTime`/`Length` actually changed.

**Close SimHub before building.** While it runs it holds `RaceNotifier.dll` open, the post-build
XCOPY fails with `Sharing violation`, and the installed plugin silently stays on the old build.
Always re-read the deployed file's version after a build rather than assuming the copy landed.

**Tests** — no SimHub install or running sim required:

```powershell
dotnet test RaceNotifier.Tests
dotnet test RaceNotifier.Tests --filter "FullyQualifiedName~TriggerEngineTests"   # one class
dotnet test RaceNotifier.Tests --filter "FullyQualifiedName~GettingIntoTheCar"    # one test
```

**Smoke test** — the settings panel and the live send path, neither of which the unit tests reach.
Needs a Release build of the plugin first. Exit code is the number of failed checks.

```powershell
& $msbuild tools\SmokeTest\SmokeTest.csproj -t:Rebuild -p:Configuration=Debug
.\tools\SmokeTest\bin\SmokeTest.exe
```

`log4net:ERROR Failed to find configuration section` in its output is expected and harmless.

**Deploy to the sim rig** — see the `simrig-deploy-procedure` memory for the share path and the
backup/verify steps. Ask before deploying; never while the user is racing.

## Layout that matters

| Path | Rule |
| --- | --- |
| `RaceNotifier/Telemetry/`, `RaceNotifier/Settings/` | **Pure layer.** No `SimHub.*`, `GameReaderCommon.*`, `iRacingSDK.*` or WPF types, ever. |
| `RaceNotifier/RaceNotifierPlugin.cs`, `IRacingRawReader.cs`, `Notifications/`, `UI/` | Everything that touches SimHub, iRacing or WPF. |
| `RaceNotifier.Tests` | **Links** the pure sources rather than referencing the project. |
| `tools/SmokeTest` | Deliberately **outside** `RaceNotifier.sln`. |

`RaceNotifier.Tests` linking (not referencing) is what lets `dotnet test` run with no SimHub install
— and it makes the pure-layer rule a compile error rather than a convention. If you leak a SimHub or
WPF dependency into `Telemetry\` or `Settings\`, the test project stops building. Don't "fix" that by
switching to a ProjectReference.

**`RaceNotifier.csproj` is an old-style project with an explicit `<Compile Include=…>` list.** Every
new `.cs` file must be added by hand or it silently won't compile into the plugin.

## Architecture

`DataUpdate` runs on SimHub's data thread at ~60 Hz and drives everything:

1. Read flags and pit state **once**, from normalized `StatusDataBase`.
2. `IRacingRawReader` optionally overlays iRacing-only values (fail-soft; returns false for every
   other sim and after any error).
3. Build `TelemetrySnapshot` (for `{variable}` substitution) and `TriggerState` (for edge detection)
   from those same values, so the two can never disagree about what is on track.
4. `TriggerEngine.Evaluate` detects edges and returns the message indexes to fire.
5. `NotificationDispatcher.FireByActionIndex(idx, "trigger", automatic: true)` — the same entry point
   a bound button uses, so validation, cooldown, rendering and queueing are shared.

### Invariants that break quietly

The **order inside `Evaluate` is load-bearing**. Full reasoning is in `docs/architecture.md`; the
short version:

- The first sample after the game starts, or after a session change, **must never fire** — it only
  establishes a baseline.
- The baseline **advances before the suppression gates**, so an edge occurring while replays /
  spectating / automatic messages are muted is consumed rather than replayed on unmute.

Several trigger rules exist because the obvious version was wrong on a real sim rig. Don't remove one
without reproducing on hardware first:

- Pit edges are debounced over 3 samples (`IsInPitLane` flickers on tow/reset).
- Entering the pit lane requires having driven (`SpeedKmh` latch) — the game reads as running on the
  garage screen, so climbing into the car raises a genuine `0 → 1` edge.
- Entering the pit lane also requires `IsInPit == 0` — a reset teleports into the box, and the
  pre-reset speed persists a frame or two, so speed alone doesn't catch it.
- Best-lap improvements only update the baseline with *usable* values; a transient `0` would poison
  it and swallow every later personal best.

### Threading

Three threads: SimHub's data thread (`DataUpdate`), the WPF UI thread (settings panel), and the
`RaceNotifierSender` worker.

- `TriggerPlan` is immutable, deep-copied on the UI thread and swapped into a `volatile` field.
  Rebuilt from exactly two places: `Init` and `PersistSettings`.
- The settings UI **replaces** lists rather than mutating them. The dispatcher enumerates
  `Presets`/`Destinations` on the data thread, so an in-place `Add`/`Remove` throws
  "Collection was modified" *there*. `EnsureInitialized` follows the same rule.
- `EnsureInitialized` is skipped on the automatic path — it is a writer.
- Nothing may escape `DataUpdate`.

### Per-tick cost

`DataUpdate` must not allocate in steady state. `TriggerState` is a struct; `TelemetrySnapshot` is
reallocated only when a value changes, which is why **every field on it must be discrete** (flags,
lap number, position, completed lap time). Adding a continuously-varying field like `CurrentLapTime`
or fuel would allocate every tick. Strings published for dashboard properties are rebuilt on change
only — `enum.ToString()` allocates on every call.

## Conventions

- **Version lives only in `Properties/AssemblyInfo.cs`** and is read by reflection at startup. Don't
  hardcode it anywhere else.
- SimHub prefixes actions, events and properties with the **class** name, so the real names are
  `RaceNotifierPlugin.SendMessageN`, `RaceNotifierPlugin.LastSendStatus`, and so on.
- Messages are capped at `RaceNotifierSettings.MaxMessages` (10). All ten actions are registered at
  `Init`, which is what makes an added message immediately bindable.
- Persisted enum values are pinned and must stay stable (`DestinationType` skips 1 deliberately).
  Settings are hand-editable JSON and C# does not range-check enums on deserialization, so validate
  before using an enum value as a shift count.
- Don't record roadmaps or planned features in the README or in memory — document what exists.
- `docs/telemetry-coverage.md` records what SimHub's telemetry provides, what it omits, and the
  sim-specific quirks behind the trigger rules. Update it when you learn something new on the rig.

## Verifying a change

1. `dotnet test RaceNotifier.Tests`
2. `tools/SmokeTest` for anything touching the settings UI or the send path.
3. **The sim rig — a hard gate. See below.**

Steps 1 and 2 cannot tell you whether the values arriving from a given sim mean what you think.
Telemetry is read from local shared memory, so it only exists on the machine running the sim — it
cannot be observed from the dev box. Watch `SimHub\Logs\SimHub.txt` and the `TriggerArmed`,
`SessionKind`, `LastTriggerMatched` and `IRacingRawActive` dashboard properties there.

### No code merges to `main` without a rig test

**This is a hard blocker, not a preference.** Any change to code that runs inside SimHub — anything
under `RaceNotifier/`, including UI code-behind — must be live-tested on the sim rig before it merges
to `main`. Documentation-only changes are exempt; a change touching both is gated by its code part.

Build, test, review and push the branch freely. What is gated is the merge, and anything downstream
of it. Deploy to the rig, hand over a concrete checklist of what to do and what should happen, then
**wait for the result** — do not merge assuming it will pass. Never deploy while the user is racing.

The reason is empirical. The v0.2.0 trigger work reached `main`-ready with 158 passing unit tests, a
smoke harness covering the settings panel and the real send path, and a clean adversarial review. The
rig then found three bugs in one session that none of that could catch, because each depended on how
iRacing actually reports state:

- Getting into the car raised a real `IsInPitLane` `0 → 1` edge, so every session opened by
  announcing a pit stop to the team.
- "Reset to pits" did the same, and the pre-reset speed lingered a frame or two, so a speed check
  alone did not catch it.
- `{flag}` rendered `none` for a meatball, because iRacing sets `Flag_Orange` while leaving
  `Flag_Name` blank — the trigger fired while the message said nothing was happening.

Local tests prove our logic is self-consistent. Only the rig proves the telemetry means what we think.
